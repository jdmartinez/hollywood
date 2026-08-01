#nullable enable

using System.Diagnostics;

namespace Hollywood;

internal class ActorCell
{
    private readonly Func<Actor> _actorFactory;
    private readonly Lock _gate = new();
    private readonly Mailbox _mailbox = new();
    private readonly Action<ActorCell> _stoppedCallback;
    private readonly TaskCompletionSource<IActorRef> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Actor? _actor;
    private ActorSystem? _owner;
    private Task? _loop;
    private IActorRef _sender = ActorRefs.Nobody;
    private ActorCellState _state = ActorCellState.Accepting;

    internal ActorCell(string name, Func<Actor> actorFactory, Action<ActorCell> stoppedCallback)
    {
        Name = name;
        _actorFactory = actorFactory;
        _stoppedCallback = stoppedCallback;
        Self = new LocalActorRef(name, this);
    }

    internal string Name { get; }
    internal IActorRef Self { get; }
    internal IActorRef CurrentSender => _sender;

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
        lock (_gate)
        {
            if (_state == ActorCellState.Accepting)
            {
                _state = ActorCellState.Stopping;
                _mailbox.Complete();
            }
        }

        return _stopped.Task;
    }

    protected virtual Envelope CreateEnvelope(object message, IActorRef sender) =>
        new(message, sender);

    protected virtual ValueTask ProcessAsync(Envelope envelope) =>
        InvokeActorAsync(
            ActorInvocationPhase.Message,
            () => _actor!.DispatchAsync(envelope.Message));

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
            cancellationToken.ThrowIfCancellationRequested();
            _actor = InvokeActor(
                ActorInvocationPhase.Construction,
                _actorFactory)
                ?? throw new InvalidOperationException(
                    "The actor factory returned null.");
            cancellationToken.ThrowIfCancellationRequested();
            _actor.SetSelf(Self);
            await InvokeActorAsync(
                ActorInvocationPhase.Startup,
                () => _actor.RunPreStartAsync(cancellationToken));
            cancellationToken.ThrowIfCancellationRequested();
            _ready.TrySetResult(Self);

            while (await _mailbox.WaitToReadAsync())
            {
                Envelope? envelope;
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

                    _sender = envelope!.Sender;
                }

                try
                {
                    await ProcessAsync(envelope!);
                }
                finally
                {
                    _sender = ActorRefs.Nobody;
                }
            }
        }
        catch (Exception exception)
        {
            _ready.TrySetException(exception);
        }
        finally
        {
            lock (_gate)
            {
                _state = ActorCellState.Stopping;
                _mailbox.Complete();
            }

            if (_actor is not null)
            {
                try
                {
                    await InvokeActorAsync(
                        ActorInvocationPhase.Cleanup,
                        _actor.RunPostStopAsync);
                }
                catch (Exception exception)
                {
                    Trace.TraceError(
                        "Actor cleanup failed for '{0}': {1}",
                        Name,
                        exception);
                }
            }

            _sender = ActorRefs.Nobody;
            _mailbox.Discard();
            lock (_gate)
            {
                _state = ActorCellState.Stopped;
            }

            _stoppedCallback(this);
            _stopped.TrySetResult();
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
        ActorInvocationPhase phase,
        Func<ValueTask> action)
    {
        var invocation = ActorInvocation.Enter(this, _actor, phase);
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
