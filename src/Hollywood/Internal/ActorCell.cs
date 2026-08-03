#nullable enable

using System.Diagnostics;

namespace Hollywood;

internal class ActorCell
{
    private readonly Func<Actor> _actorFactory;
    private readonly Lock _gate = new();
    private readonly Mailbox _mailbox = new();
    private readonly Action<ActorCell> _stoppedCallback;
    private readonly Action<ActorFailure>? _failureHandler;
    private readonly TaskCompletionSource<IActorRef> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Actor? _actor;
    private ActorSystem? _owner;
    private Task? _loop;
    private Type _actorType = typeof(Actor);
    private CancellationTokenSource? _restartCancellation;
    private ActorCellState _state = ActorCellState.Accepting;

    internal ActorCell(
        string name,
        Func<Actor> actorFactory,
        Action<ActorCell> stoppedCallback,
        Action<ActorFailure>? failureHandler = null)
    {
        Name = name;
        _actorFactory = actorFactory;
        _stoppedCallback = stoppedCallback;
        _failureHandler = failureHandler;
        Self = new LocalActorRef(name, this);
    }

    internal string Name { get; }
    internal IActorRef Self { get; }

    internal void AttachOwner(ActorSystem owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        _owner = owner;
    }

    internal bool BelongsTo(ActorSystem owner) => ReferenceEquals(_owner, owner);

    internal Task<IActorRef> StartAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _loop ??= RunAsync(cancellationToken);
        }

        return AwaitReadyAsync(cancellationToken);
    }

    internal void Send(object message, IActorRef sender)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(sender);
        lock (_gate)
        {
            if (_state == ActorCellState.Accepting)
            {
                _mailbox.Enqueue(CreateEnvelope(message, sender));
            }
        }
    }

    internal void RequestStop() => _ = StopAsync();

    internal Task StopAsync()
    {
        CancellationTokenSource? restartCancellation = null;
        lock (_gate)
        {
            if (_state == ActorCellState.Accepting)
            {
                restartCancellation = RequestStopLocked();
            }
        }

        CancelRestart(restartCancellation);
        return _stopped.Task;
    }

    private CancellationTokenSource? RequestStopLocked()
    {
        _state = ActorCellState.Stopping;
        _mailbox.Complete();
        return _restartCancellation;
    }

    protected virtual Envelope CreateEnvelope(object message, IActorRef sender) =>
        new(message, sender);

    protected virtual ValueTask ProcessAsync(Envelope envelope)
    {
        var actor = _actor
            ?? throw new InvalidOperationException("The actor instance is not ready.");
        return InvokeActorAsync(
            actor,
            new MessageInvocationPhase(envelope.Sender),
            () => actor.DispatchAsync(envelope.Message));
    }

    protected virtual ValueTask<bool> WaitToReadAsync() =>
        _mailbox.WaitToReadAsync();

    private async Task<IActorRef> AwaitReadyAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            return await _ready.Task.WaitAsync(cancellationToken);
        }
        catch
        {
            await StopAsync();
            throw;
        }
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        await Task.Yield();

        try
        {
            await StartActorAsync(cancellationToken, previousActor: null);
            _ready.TrySetResult(Self);

            while (await WaitToReadAsync())
            {
                Envelope envelope;
                lock (_gate)
                {
                    if (_state != ActorCellState.Accepting)
                    {
                        break;
                    }

                    if (!_mailbox.TryTake(out envelope))
                    {
                        continue;
                    }
                }

                try
                {
                    await ProcessAsync(envelope);
                }
                catch (Exception exception)
                {
                    var failure = CreateFailure(
                        _actor,
                        envelope.Message.GetType(),
                        exception);
                    ReportFailure(failure);
                    if (ShouldRestart(failure))
                    {
                        await RestartAsync();
                    }
                }
            }
        }
        catch (Exception exception)
        {
            if (_ready.Task.IsCompletedSuccessfully)
            {
                ReportFailure(CreateFailure(_actor, null, exception));
            }
            else
            {
                _ready.TrySetException(exception);
            }
        }
        finally
        {
            await StopAndCleanupAsync();
        }
    }

    private async ValueTask StartActorAsync(
        CancellationToken cancellationToken,
        Actor? previousActor)
    {
        if (previousActor is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }

        var actor = InvokeActor(
            ConstructionInvocationPhase.Instance,
            _actorFactory)
            ?? throw new InvalidOperationException(
                "The actor factory returned null.");
        if (previousActor is not null && ReferenceEquals(actor, previousActor))
        {
            throw new InvalidOperationException(
                "The actor factory must return a fresh actor instance.");
        }

        _actor = actor;
        _actorType = actor.GetType();
        actor.SetSelf(Self);
        cancellationToken.ThrowIfCancellationRequested();
        await InvokeActorAsync(
            actor,
            StartupInvocationPhase.Instance,
            () => actor.RunPreStartAsync(cancellationToken));
        cancellationToken.ThrowIfCancellationRequested();
    }

    private async ValueTask RestartAsync()
    {
        var failedActor = _actor;
        _actor = null;
        if (failedActor is not null)
        {
            await CleanupActorAsync(failedActor);
        }

        CancellationTokenSource? restartCancellation;
        lock (_gate)
        {
            if (_state != ActorCellState.Accepting)
            {
                return;
            }

            restartCancellation = new CancellationTokenSource();
            _restartCancellation = restartCancellation;
        }

        try
        {
            try
            {
                await StartActorAsync(restartCancellation.Token, failedActor);
            }
            catch (OperationCanceledException)
                when (restartCancellation.IsCancellationRequested && !IsAccepting())
            {
            }
        }
        finally
        {
            lock (_gate)
            {
                if (ReferenceEquals(_restartCancellation, restartCancellation))
                {
                    _restartCancellation = null;
                }
            }
        }
    }

    private async ValueTask StopAndCleanupAsync()
    {
        CancellationTokenSource? restartCancellation = null;
        lock (_gate)
        {
            if (_state == ActorCellState.Accepting)
            {
                restartCancellation = RequestStopLocked();
            }
        }

        CancelRestart(restartCancellation);
        var actor = _actor;
        _actor = null;
        if (actor is not null)
        {
            await CleanupActorAsync(actor);
        }

        _mailbox.Discard();
        lock (_gate)
        {
            _state = ActorCellState.Stopped;
        }

        try
        {
            _stoppedCallback(this);
        }
        catch (Exception exception)
        {
            Trace.TraceError("Actor stop callback failed for '{0}': {1}", Name, exception);
        }
        finally
        {
            _stopped.TrySetResult();
        }
    }

    private async ValueTask CleanupActorAsync(Actor actor)
    {
        try
        {
            await InvokeActorAsync(
                actor,
                CleanupInvocationPhase.Instance,
                actor.RunPostStopAsync);
        }
        catch (Exception exception)
        {
            ReportFailure(CreateFailure(actor, null, exception));
        }
    }

    private static void CancelRestart(CancellationTokenSource? cancellation)
    {
        try
        {
            cancellation?.Cancel();
        }
        catch
        {
        }
    }

    private bool IsAccepting()
    {
        lock (_gate)
        {
            return _state == ActorCellState.Accepting;
        }
    }

    private bool ShouldRestart(ActorFailure failure)
    {
        if (failure.MessageType is null)
        {
            return false;
        }

        return IsAccepting();
    }

    private ActorFailure CreateFailure(
        Actor? actor,
        Type? messageType,
        Exception exception) =>
        new(
            Name,
            actor?.GetType() ?? _actor?.GetType() ?? _actorType,
            messageType,
            exception);

    private void ReportFailure(ActorFailure failure)
    {
        try
        {
            if (_failureHandler is not null)
            {
                _failureHandler(failure);
                return;
            }

            var actorType = failure.ActorType.FullName ?? failure.ActorType.Name;
            var messageType = failure.MessageType?.FullName ?? "none";
            Trace.TraceError(
                "Actor '{0}' of type '{1}' failed for message type '{2}': {3}",
                failure.ActorName,
                actorType,
                messageType,
                failure.Exception);
        }
        catch
        {
        }
    }

    private T InvokeActor<T>(ActorInvocationPhase phase, Func<T> action)
    {
        var invocation = ActorInvocation.Enter(this, null, phase);
        try
        {
            return action();
        }
        finally
        {
            invocation.Dispose();
        }
    }

    private async ValueTask InvokeActorAsync(
        Actor actor,
        ActorInvocationPhase phase,
        Func<ValueTask> action)
    {
        var invocation = ActorInvocation.Enter(this, actor, phase);
        try
        {
            await action();
        }
        finally
        {
            invocation.Dispose();
        }
    }
}
