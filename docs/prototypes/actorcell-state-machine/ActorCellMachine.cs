using System.Collections.Concurrent;
using System.Threading.Channels;

namespace ActorCellStateMachinePrototype;

internal enum Lifecycle
{
    Accepting,
    Stopping,
    Stopped
}

internal enum Phase
{
    Starting,
    Recovering,
    Waiting,
    Processing,
    Restarting,
    AwaitingRestartDecision,
    PostStop,
    Discarding,
    Disposing,
    Releasing,
    Done
}

internal sealed record CellHooks(
    Action<ActorCellMachine> Create,
    Func<ValueTask> Recover,
    Func<string, ValueTask> Receive,
    Func<ValueTask> PostStop,
    Func<ValueTask> DisposeScope)
{
    public static CellHooks CreateDefault(Func<string, ValueTask>? receive = null) => new(
        _ => { },
        () => ValueTask.CompletedTask,
        receive ?? (_ => ValueTask.CompletedTask),
        () => ValueTask.CompletedTask,
        () => ValueTask.CompletedTask);
}

internal sealed record CellSnapshot(
    string Name,
    int Identity,
    Lifecycle Lifecycle,
    Phase Phase,
    int Pending,
    int Accepted,
    int Rejected,
    int Handled,
    int FailedMessages,
    int Discarded,
    int Restarts,
    int Failures,
    string[] Trace);

internal sealed class ActorCellMachine
{
    private static int _nextIdentity;
    private readonly object _gate = new();
    private readonly Channel<string> _mailbox = Channel.CreateUnbounded<string>(
        new UnboundedChannelOptions { SingleReader = true });
    private readonly CellHooks _hooks;
    private readonly Action<ActorCellMachine> _releaseName;
    private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _stopRequested = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ConcurrentQueue<string> _trace = new();
    private int _lifecycle = (int)Lifecycle.Accepting;
    private int _phase = (int)Phase.Starting;
    private int _pending;
    private int _accepted;
    private int _rejected;
    private int _handled;
    private int _failedMessages;
    private int _discarded;
    private int _restarts;
    private int _failures;
    private bool _hasInstance;

    public ActorCellMachine(string name, CellHooks hooks, Action<ActorCellMachine> releaseName)
    {
        Name = name;
        Identity = Interlocked.Increment(ref _nextIdentity);
        _hooks = hooks;
        _releaseName = releaseName;
        Record(Phase.Starting);
    }

    public string Name { get; }
    public int Identity { get; }
    public Lifecycle Lifecycle => (Lifecycle)Volatile.Read(ref _lifecycle);
    public Phase Phase => (Phase)Volatile.Read(ref _phase);
    public Task Completion => _completion.Task;

    public void Start()
    {
        try
        {
            _hooks.Create(this);
            _hasInstance = true;
            _ = RunAsync();
        }
        catch
        {
            _mailbox.Writer.TryComplete();
            Record(Phase.Discarding);
            while (_mailbox.Reader.TryRead(out _))
            {
                Interlocked.Decrement(ref _pending);
                Interlocked.Increment(ref _discarded);
            }
            Interlocked.Exchange(ref _lifecycle, (int)Lifecycle.Stopped);
            _trace.Enqueue("Lifecycle:Stopped");
            Record(Phase.Releasing);
            _releaseName(this);
            Record(Phase.Done);
            _completion.TrySetResult();
            throw;
        }
    }

    public void Tell(string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        Interlocked.Increment(ref _pending);
        if (Lifecycle == Lifecycle.Accepting && _mailbox.Writer.TryWrite(message))
        {
            Interlocked.Increment(ref _accepted);
            return;
        }

        Interlocked.Decrement(ref _pending);
        Interlocked.Increment(ref _rejected);
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (Lifecycle == Lifecycle.Accepting)
            {
                Volatile.Write(ref _lifecycle, (int)Lifecycle.Stopping);
                _trace.Enqueue("Lifecycle:Stopping");
                _mailbox.Writer.TryComplete();
                _stopRequested.TrySetResult();
            }
        }

        return cancellationToken.CanBeCanceled
            ? Completion.WaitAsync(cancellationToken)
            : Completion;
    }

    public CellSnapshot Snapshot() => new(
        Name,
        Identity,
        Lifecycle,
        Phase,
        Volatile.Read(ref _pending),
        Volatile.Read(ref _accepted),
        Volatile.Read(ref _rejected),
        Volatile.Read(ref _handled),
        Volatile.Read(ref _failedMessages),
        Volatile.Read(ref _discarded),
        Volatile.Read(ref _restarts),
        Volatile.Read(ref _failures),
        _trace.ToArray());

    private async Task RunAsync()
    {
        try
        {
            if (Lifecycle == Lifecycle.Accepting)
            {
                Record(Phase.Recovering);
                await _hooks.Recover();
            }

            while (Lifecycle == Lifecycle.Accepting)
            {
                Record(Phase.Waiting);
                if (!await _mailbox.Reader.WaitToReadAsync())
                    break;

                string? message = null;
                lock (_gate)
                {
                    if (Lifecycle == Lifecycle.Accepting && _mailbox.Reader.TryRead(out message))
                    {
                        Interlocked.Decrement(ref _pending);
                        Record(Phase.Processing);
                    }
                }

                if (message is null)
                    continue;

                try
                {
                    await _hooks.Receive(message);
                    Interlocked.Increment(ref _handled);
                }
                catch (Exception error)
                {
                    Interlocked.Increment(ref _failedMessages);
                    Report(error);
                    if (!await RestartAsync())
                        break;
                }
            }
        }
        catch (Exception error)
        {
            Report(error);
            Record(Phase.AwaitingRestartDecision);
            await _stopRequested.Task;
        }
        finally
        {
            await FinishStopAsync();
        }
    }

    private async ValueTask<bool> RestartAsync()
    {
        lock (_gate)
        {
            if (Lifecycle != Lifecycle.Accepting)
                return false;
            Record(Phase.Restarting);
        }

        await DisposeInstanceAsync();
        if (Lifecycle != Lifecycle.Accepting)
            return false;

        lock (_gate)
        {
            if (Lifecycle != Lifecycle.Accepting)
                return false;
            Record(Phase.Restarting);
        }

        _hooks.Create(this);
        _hasInstance = true;
        Interlocked.Increment(ref _restarts);
        if (Lifecycle != Lifecycle.Accepting)
            return false;

        Record(Phase.Recovering);
        await _hooks.Recover();
        return Lifecycle == Lifecycle.Accepting;
    }

    private async Task FinishStopAsync()
    {
        if (Interlocked.CompareExchange(
                ref _lifecycle,
                (int)Lifecycle.Stopping,
                (int)Lifecycle.Accepting) == (int)Lifecycle.Accepting)
        {
            _trace.Enqueue("Lifecycle:Stopping");
            _mailbox.Writer.TryComplete();
            _stopRequested.TrySetResult();
        }

        if (_hasInstance)
        {
            Record(Phase.PostStop);
            try
            {
                await _hooks.PostStop();
            }
            catch (Exception error)
            {
                Report(error);
            }
        }

        Record(Phase.Discarding);
        while (_mailbox.Reader.TryRead(out _))
        {
            Interlocked.Decrement(ref _pending);
            Interlocked.Increment(ref _discarded);
        }

        await DisposeInstanceAsync();
        Volatile.Write(ref _lifecycle, (int)Lifecycle.Stopped);
        _trace.Enqueue("Lifecycle:Stopped");
        Record(Phase.Releasing);
        _releaseName(this);
        Record(Phase.Done);
        _completion.TrySetResult();
    }

    private async ValueTask DisposeInstanceAsync()
    {
        if (!_hasInstance)
            return;

        Record(Phase.Disposing);
        try
        {
            await _hooks.DisposeScope();
        }
        catch (Exception error)
        {
            Report(error);
        }
        finally
        {
            _hasInstance = false;
        }
    }

    private void Record(Phase phase)
    {
        Volatile.Write(ref _phase, (int)phase);
        _trace.Enqueue($"Phase:{phase}");
    }

    private void Report(Exception error)
    {
        Interlocked.Increment(ref _failures);
        _trace.Enqueue($"Failure:{error.GetType().Name}");
    }
}

internal sealed class ActorSystemMachine : IAsyncDisposable
{
    private readonly object _gate = new();
    private readonly Dictionary<string, ActorCellMachine> _cells = new(StringComparer.OrdinalIgnoreCase);
    private bool _stopping;

    public int Count
    {
        get
        {
            lock (_gate)
                return _cells.Count;
        }
    }

    public ActorCellMachine Spawn(string name, CellHooks hooks)
    {
        ActorCellMachine cell;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_stopping, this);
            if (_cells.ContainsKey(name))
                throw new InvalidOperationException($"The actor name '{name}' is in use.");

            cell = new ActorCellMachine(name, hooks, ReleaseName);
            _cells.Add(name, cell);
        }

        cell.Start();
        return cell;
    }

    public async ValueTask DisposeAsync()
    {
        ActorCellMachine[] cells;
        lock (_gate)
        {
            if (_stopping)
            {
                cells = _cells.Values.ToArray();
            }
            else
            {
                _stopping = true;
                cells = _cells.Values.ToArray();
            }
        }

        await Task.WhenAll(cells.Select(cell => cell.StopAsync()));
    }

    private void ReleaseName(ActorCellMachine cell)
    {
        lock (_gate)
        {
            if (_cells.TryGetValue(cell.Name, out var current) && ReferenceEquals(current, cell))
                _cells.Remove(cell.Name);
        }
    }
}
