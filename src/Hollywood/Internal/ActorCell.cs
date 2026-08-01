#nullable enable

using System.Diagnostics;

namespace Hollywood;

internal class ActorCell
{
    private static readonly AsyncLocal<ActorCell?> _current = new();
    private readonly Func<Actor> _actorFactory;
    private readonly Lock _gate = new();
    private readonly Mailbox _mailbox = new();
    private readonly Action<ActorCell> _stoppedCallback;
    private readonly TaskCompletionSource<IActorRef> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Actor? _actor;
    private ActorSystem? _owner;
    private Task? _loop;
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
    internal static IActorRef? CurrentSelf => _current.Value?.Self;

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
            _actor = InvokeWithCurrent(_actorFactory)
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

            _mailbox.Discard();
            lock (_gate)
            {
                _state = ActorCellState.Stopped;
            }

            _stoppedCallback(this);
            _stopped.TrySetResult();
        }
    }

    private T InvokeWithCurrent<T>(Func<T> action)
    {
        var previous = _current.Value;
        _current.Value = this;
        try
        {
            return action();
        }
        finally
        {
            _current.Value = previous;
        }
    }

    private async ValueTask InvokeActorAsync(
        ActorInvocationPhase phase,
        Func<ValueTask> action)
    {
        var previous = _current.Value;
        _current.Value = this;
        var invocation = ActorInvocation.Enter(_actor!, phase);
        try
        {
            await action();
        }
        finally
        {
            invocation.Dispose();
            _current.Value = previous;
        }
    }
}
