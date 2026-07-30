#nullable enable

namespace Hollywood;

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
            _loop ??= RunAsync();
        }

        return AwaitReadyAsync(cancellationToken);
    }

    internal virtual void Send(object message)
    {
        lock (_gate)
        {
            if (_state == ActorCellState.Accepting)
            {
                _mailbox.Enqueue(CreateEnvelope(message));
            }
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

    protected virtual Envelope CreateEnvelope(object message) => new(message);

    protected virtual ValueTask ProcessAsync(Envelope envelope) =>
        _actor!.DispatchAsync(envelope.Message);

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

    private async Task RunAsync()
    {
        await Task.Yield();

        try
        {
            _actor = _actorFactory()
                ?? throw new InvalidOperationException(
                    "The actor factory returned null.");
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
            _ready.TrySetException(exception);
        }
        finally
        {
            lock (_gate)
            {
                _state = ActorCellState.Stopping;
                _mailbox.Complete();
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
