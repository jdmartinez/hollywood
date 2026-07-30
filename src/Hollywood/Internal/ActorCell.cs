#nullable enable

using System.Diagnostics;

namespace Hollywood;

internal enum ActorCellState
{
    Accepting,
    Stopping,
    Stopped
}

internal class ActorCell
{
    private readonly Func<Actor> _actorFactory;
    private readonly object _gate = new();
    private readonly Mailbox _mailbox = new();
    private readonly TaskCompletionSource<IActorRef> _ready = new(
        TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Action<ActorCell> _stoppedCallback;
    private readonly TaskCompletionSource _stopped = new(
        TaskCreationOptions.RunContinuationsAsynchronously);
    private Actor? _actor;
    private Task? _loop;
    private ActorCellState _state = ActorCellState.Accepting;

    internal ActorCell(
        string name,
        Func<Actor> actorFactory,
        Action<ActorCell> stoppedCallback)
    {
        Name = name;
        _actorFactory = actorFactory;
        _stoppedCallback = stoppedCallback;
        Self = new LocalActorRef(name, this);
    }

    internal string Name { get; }
    internal IActorRef Self { get; }

    internal Task<IActorRef> StartAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _loop ??= RunAsync(cancellationToken);
        }

        return AwaitReadyAsync(cancellationToken);
    }

    internal virtual void Send(object message, IActorRef sender)
    {
        lock (_gate)
        {
            if (_state != ActorCellState.Accepting)
            {
                return;
            }

            _mailbox.Enqueue(CreateEnvelope(message, sender));
        }
    }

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

    protected virtual async ValueTask ProcessAsync(Envelope envelope)
    {
        using var invocation = ActorInvocation.Enter(Self, envelope.Sender);
        await _actor!.DispatchAsync(envelope.Message);
    }

    private async Task<IActorRef> AwaitReadyAsync(CancellationToken cancellationToken)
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
        Exception? startupFailure = null;

        try
        {
            using (ActorInvocation.Enter(Self, ActorRefs.Nobody))
            {
                _actor = _actorFactory()
                    ?? throw new InvalidOperationException(
                        "The actor factory returned null.");
                _actor.Initialize(Self);
                await _actor.StartAsync(cancellationToken);
            }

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
                }

                await ProcessAsync(envelope!);
            }
        }
        catch (Exception exception)
        {
            if (!_ready.TrySetException(exception))
            {
                Trace.TraceError(
                    "Actor '{0}' stopped after failure: {1}",
                    Name,
                    exception.GetType().FullName);
            }
            else
            {
                startupFailure = exception;
            }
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
                    using var invocation = ActorInvocation.Enter(Self, ActorRefs.Nobody);
                    await _actor.StopAsync();
                }
                catch (Exception exception)
                {
                    if (startupFailure is null)
                    {
                        Trace.TraceError(
                            "Actor '{0}' cleanup failed: {1}",
                            Name,
                            exception.GetType().FullName);
                    }
                }
            }

            _mailbox.Discard();
            lock (_gate)
            {
                _state = ActorCellState.Stopped;
            }

            _stoppedCallback(this);
            _stopped.TrySetResult();
        }
    }
}
