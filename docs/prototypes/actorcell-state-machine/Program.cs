using System.Collections.Concurrent;
using ActorCellStateMachinePrototype;

var scenarios = new (string Name, Func<Task<ScenarioResult>> Run)[]
{
    ("Start, recovery, wait, and duplicate spawn", StartAndWaitAsync),
    ("Stop during message processing", StopDuringProcessingAsync),
    ("Restart and snapshot recovery", RestartAndRecoverAsync),
    ("Stop during restart", StopDuringRestartAsync),
    ("Stop during snapshot recovery", StopDuringRecoveryAsync),
    ("PostStop failure, name reuse, and stale reference", NameReuseAsync),
    ("Host shutdown during spawn", ShutdownDuringSpawnAsync)
};

if (args.Contains("--all", StringComparer.OrdinalIgnoreCase))
{
    var results = new List<ScenarioResult>();
    foreach (var scenario in scenarios)
        results.Add(await scenario.Run());

    RenderResults(results);
    return results.All(result => result.Passed) ? 0 : 1;
}

while (true)
{
    Console.Clear();
    Console.WriteLine("\e[1mPROTOTYPE — ActorCell state machine\e[0m");
    Console.WriteLine("Question: Can three shared lifecycle states make every required race safe?\n");
    for (var index = 0; index < scenarios.Length; index++)
        Console.WriteLine($"\e[1m[{index + 1}]\e[0m {scenarios[index].Name}");
    Console.WriteLine("\e[1m[a]\e[0m Run all checks");
    Console.WriteLine("\e[1m[q]\e[0m Quit");

    var key = Console.ReadKey(true).KeyChar;
    if (key is 'q' or 'Q')
        return 0;

    List<ScenarioResult>? selected = key is 'a' or 'A'
        ? new List<ScenarioResult>()
        : null;

    if (selected is not null)
    {
        foreach (var scenario in scenarios)
            selected.Add(await scenario.Run());
    }
    else if (char.IsDigit(key) && key - '1' < scenarios.Length)
    {
        selected = [await scenarios[key - '1'].Run()];
    }

    if (selected is null)
        continue;

    Console.Clear();
    RenderResults(selected);
    Console.WriteLine("\nPress any key to return.");
    Console.ReadKey(true);
}

static async Task<ScenarioResult> StartAndWaitAsync()
{
    var result = new ScenarioResult("Start, recovery, wait, and duplicate spawn");
    await using var system = new ActorSystemMachine();
    var recovery = new AsyncGate();
    var received = new ConcurrentQueue<string>();
    var cell = system.Spawn("Alpha", CellHooks.CreateDefault(message =>
    {
        received.Enqueue(message);
        return ValueTask.CompletedTask;
    }) with
    {
        Create = self => self.Tell("queued-during-construction"),
        Recover = recovery.PauseAsync
    });

    await recovery.Entered;
    result.Capture("Construction queues through Self before recovery", cell);
    cell.Tell("queued-during-recovery");
    result.Capture("Tell queues during recovery", cell);

    CheckThrows<InvalidOperationException>(() => system.Spawn("ALPHA", CellHooks.CreateDefault()));
    result.Capture("Case-insensitive duplicate stays rejected", cell);
    recovery.Release();
    await WaitUntilAsync(() => cell.Snapshot() is { Handled: 2, Phase: Phase.Waiting });
    result.Capture("Recovery finishes, queued messages run, then the cell waits", cell);
    Check(received.ToArray().SequenceEqual(["queued-during-construction", "queued-during-recovery"]), "Construction and recovery messages must keep FIFO order.");

    await Task.WhenAll(
        Task.Run(() => cell.Tell("raced-with-stop")),
        Task.Run(() => cell.StopAsync()));
    result.Capture("Stop racing the next mailbox read loses no message", cell);
    var stopped = cell.Snapshot();
    Check(stopped.Accepted + stopped.Rejected == 3, "The raced message must be accepted or rejected once.");
    Check(stopped.Handled + stopped.Discarded == stopped.Accepted, "Every accepted message must finish or be discarded.");

    CheckThrows<InvalidOperationException>(() => system.Spawn("failed", CellHooks.CreateDefault() with
    {
        Create = self =>
        {
            self.Tell("discard-me");
            throw new InvalidOperationException("expected factory failure");
        }
    }));
    Check(system.Count == 0, "Factory failure must discard work and release the name.");
    var retry = system.Spawn("FAILED", CellHooks.CreateDefault());
    await retry.StopAsync();
    return result.Pass();
}

static async Task<ScenarioResult> StopDuringProcessingAsync()
{
    var result = new ScenarioResult("Stop during message processing");
    await using var system = new ActorSystemMachine();
    var receive = new AsyncGate();
    var postStopCalls = 0;
    var cell = system.Spawn("worker", CellHooks.CreateDefault(receive.PauseAsync) with
    {
        PostStop = () =>
        {
            Interlocked.Increment(ref postStopCalls);
            return ValueTask.CompletedTask;
        }
    });

    cell.Tell("current");
    await receive.Entered;
    result.Capture("The current message is active", cell);
    cell.Tell("pending");
    result.Capture("A later message waits", cell);
    var stop = cell.StopAsync();
    result.Capture("Stop closes message input", cell);
    cell.Tell("late");
    result.Capture("Tell after stop is rejected", cell);
    receive.Release();
    await stop;
    result.Capture("The current message finishes and pending work is discarded", cell);

    var snapshot = cell.Snapshot();
    Check(snapshot.Handled == 1, "The current message must finish.");
    Check(snapshot.Discarded == 1, "The pending message must be discarded.");
    Check(snapshot.Rejected == 1, "The late message must be rejected.");
    Check(postStopCalls == 1, "PostStop must run once.");
    return result.Pass();
}

static async Task<ScenarioResult> RestartAndRecoverAsync()
{
    var result = new ScenarioResult("Restart and snapshot recovery");
    await using var system = new ActorSystemMachine();
    var restartDisposal = new AsyncGate();
    var restartRecovery = new AsyncGate();
    var creates = 0;
    var recoveries = 0;
    var disposals = 0;
    var received = new ConcurrentQueue<string>();

    var hooks = new CellHooks(
        _ => Interlocked.Increment(ref creates),
        () => Interlocked.Increment(ref recoveries) == 2
            ? restartRecovery.PauseAsync()
            : ValueTask.CompletedTask,
        message =>
        {
            if (message == "fail")
                throw new InvalidOperationException("expected message failure");
            received.Enqueue(message);
            return ValueTask.CompletedTask;
        },
        () => ValueTask.CompletedTask,
        () => Interlocked.Increment(ref disposals) == 1
            ? restartDisposal.PauseAsync()
            : ValueTask.CompletedTask);

    var cell = system.Spawn("restartable", hooks);
    await WaitUntilAsync(() => cell.Phase == Phase.Waiting);
    cell.Tell("fail");
    await restartDisposal.Entered;
    result.Capture("The failed message starts restart", cell);
    cell.Tell("during-restart");
    result.Capture("Tell queues during restart", cell);
    restartDisposal.Release();
    await restartRecovery.Entered;
    result.Capture("The new instance recovers its snapshot", cell);
    cell.Tell("during-recovery");
    result.Capture("Tell queues during restart recovery", cell);
    restartRecovery.Release();
    await WaitUntilAsync(() => cell.Snapshot() is { Handled: 2, Phase: Phase.Waiting });
    result.Capture("Queued messages continue in FIFO order", cell);

    Check(received.ToArray().SequenceEqual(["during-restart", "during-recovery"]), "Queued message order must remain stable.");
    Check(cell.Snapshot() is { FailedMessages: 1, Restarts: 1 }, "Restart must discard only the failed message.");
    Check(creates == 2, "Restart must create one replacement instance.");
    await cell.StopAsync();
    Check(disposals == 2, "Each actor instance scope must be disposed.");
    return result.Pass();
}

static async Task<ScenarioResult> StopDuringRestartAsync()
{
    var result = new ScenarioResult("Stop during restart");
    await using var system = new ActorSystemMachine();
    var restartDisposal = new AsyncGate();
    var creates = 0;
    var postStopCalls = 0;
    var cell = system.Spawn("restart-stop", new CellHooks(
        _ => Interlocked.Increment(ref creates),
        () => ValueTask.CompletedTask,
        message => message == "fail"
            ? ValueTask.FromException(new InvalidOperationException("expected message failure"))
            : ValueTask.CompletedTask,
        () =>
        {
            Interlocked.Increment(ref postStopCalls);
            return ValueTask.CompletedTask;
        },
        restartDisposal.PauseAsync));

    await WaitUntilAsync(() => cell.Phase == Phase.Waiting);
    cell.Tell("fail");
    await restartDisposal.Entered;
    cell.Tell("pending");
    result.Capture("The failed instance scope is being disposed", cell);
    var firstStop = cell.StopAsync();
    var secondStop = cell.StopAsync();
    Check(ReferenceEquals(firstStop, secondStop), "Concurrent stop requests must share completion.");
    CheckThrows<InvalidOperationException>(() => system.Spawn("RESTART-STOP", CellHooks.CreateDefault()));
    result.Capture("Stop prevents replacement creation and keeps the name reserved", cell);
    restartDisposal.Release();
    await firstStop;
    result.Capture("Cleanup releases the name", cell);

    Check(creates == 1, "Stop during restart disposal must prevent replacement creation.");
    Check(postStopCalls == 0, "Restart must not call PostStop on the failed instance.");
    Check(cell.Snapshot().Discarded == 1, "Stop must discard the pending message.");
    var replacement = system.Spawn("restart-stop", CellHooks.CreateDefault());
    await replacement.StopAsync();
    return result.Pass();
}

static async Task<ScenarioResult> StopDuringRecoveryAsync()
{
    var result = new ScenarioResult("Stop during restart snapshot recovery");
    await using var system = new ActorSystemMachine();
    var recovery = new AsyncGate();
    var recoveryCalls = 0;
    var cell = system.Spawn("recovering", CellHooks.CreateDefault(message =>
    {
        if (message == "fail")
            throw new InvalidOperationException("expected message failure");
        return ValueTask.CompletedTask;
    }) with
    {
        Recover = () => Interlocked.Increment(ref recoveryCalls) == 2
            ? recovery.PauseAsync()
            : ValueTask.CompletedTask
    });

    await WaitUntilAsync(() => cell.Phase == Phase.Waiting);
    cell.Tell("fail");
    await recovery.Entered;
    cell.Tell("pending");
    result.Capture("Restart recovery is active with one pending message", cell);
    var stop = cell.StopAsync();
    cell.Tell("late");
    result.Capture("Stop waits for recovery and rejects later work", cell);
    recovery.Release();
    await stop;
    result.Capture("Recovery returns, then cleanup completes", cell);

    Check(cell.Snapshot() is { Handled: 0, FailedMessages: 1, Restarts: 1, Discarded: 1, Rejected: 1 }, "Stop must prevent message processing after restart recovery.");
    return result.Pass();
}

static async Task<ScenarioResult> NameReuseAsync()
{
    var result = new ScenarioResult("PostStop failure, name reuse, and stale reference");
    await using var system = new ActorSystemMachine();
    var postStop = new AsyncGate();
    var old = system.Spawn("Ticker", CellHooks.CreateDefault() with
    {
        PostStop = async () =>
        {
            await postStop.PauseAsync();
            throw new InvalidOperationException("expected PostStop failure");
        }
    });

    var stop = old.StopAsync();
    await postStop.Entered;
    old.Tell("during-post-stop");
    CheckThrows<InvalidOperationException>(() => system.Spawn("TICKER", CellHooks.CreateDefault()));
    using (var cancelled = new CancellationTokenSource())
    {
        cancelled.Cancel();
        await CheckThrowsAsync<OperationCanceledException>(() => old.StopAsync(cancelled.Token));
    }
    result.Capture("PostStop keeps the name and rejects messages", old);
    postStop.Release();
    await stop;
    result.Capture("PostStop fails, but cleanup and name release finish", old);
    Check(old.Snapshot().Failures == 1, "PostStop failure must be reported.");
    Check(system.Count == 0, "PostStop failure must not retain the name.");

    var replacement = system.Spawn("ticker", CellHooks.CreateDefault());
    result.Capture("The same name creates a new identity", replacement);
    old.Tell("stale");
    await old.StopAsync();
    replacement.Tell("new");
    await WaitUntilAsync(() => replacement.Snapshot().Handled == 1);
    result.Capture("The stale reference cannot affect the replacement", replacement);

    Check(old.Identity != replacement.Identity, "Name reuse must create a new identity.");
    Check(old.Snapshot().Rejected == 2, "The stopping and stale reference must reject messages.");
    Check(replacement.Lifecycle == Lifecycle.Accepting, "Stopping the stale reference must not stop the replacement.");
    await replacement.StopAsync();
    return result.Pass();
}

static async Task<ScenarioResult> ShutdownDuringSpawnAsync()
{
    var result = new ScenarioResult("Host shutdown during spawn");
    var system = new ActorSystemMachine();
    using var factoryEntered = new ManualResetEventSlim();
    using var releaseFactory = new ManualResetEventSlim();
    var hooks = CellHooks.CreateDefault() with
    {
        Create = _ =>
        {
            factoryEntered.Set();
            releaseFactory.Wait();
        }
    };

    var spawn = Task.Run(() => system.Spawn("hosted", hooks));
    factoryEntered.Wait(TimeSpan.FromSeconds(5));
    Check(system.Count == 1, "Spawn must reserve its name before factory work.");
    CheckThrows<InvalidOperationException>(() => system.Spawn("HOSTED", CellHooks.CreateDefault()));
    var shutdown = system.DisposeAsync().AsTask();
    CheckThrows<ObjectDisposedException>(() => system.Spawn("late", CellHooks.CreateDefault()));
    releaseFactory.Set();
    var cell = await spawn;
    await shutdown;
    result.Capture("The reserved spawn joins shutdown and stops", cell);

    Check(cell.Lifecycle == Lifecycle.Stopped, "The in-progress spawn must stop before shutdown completes.");
    Check(system.Count == 0, "Shutdown must release every name.");
    cell.Tell("stale");
    Check(cell.Snapshot().Rejected == 1, "The stopped reference must reject later messages.");
    return result.Pass();
}

static void RenderResults(IEnumerable<ScenarioResult> results)
{
    foreach (var result in results)
    {
        Console.WriteLine($"\e[1m{result.Name}: {(result.Passed ? "PASS" : "FAIL")}\e[0m");
        if (result.Error is not null)
        {
            Console.WriteLine(result.Error.Message);
            continue;
        }

        foreach (var (action, snapshot) in result.Snapshots)
        {
            Console.WriteLine($"\n\e[1m{action}\e[0m");
            Console.WriteLine($"  identity:  {snapshot.Name}#{snapshot.Identity}");
            Console.WriteLine($"  lifecycle: {snapshot.Lifecycle}");
            Console.WriteLine($"  phase:     {snapshot.Phase}");
            Console.WriteLine($"  messages:  pending={snapshot.Pending}, accepted={snapshot.Accepted}, rejected={snapshot.Rejected}");
            Console.WriteLine($"  results:   handled={snapshot.Handled}, failed={snapshot.FailedMessages}, discarded={snapshot.Discarded}");
            Console.WriteLine($"  runtime:   restarts={snapshot.Restarts}, failures={snapshot.Failures}");
        }

        var final = result.Snapshots.LastOrDefault().Snapshot;
        if (final is not null)
            Console.WriteLine($"\n  trace: {string.Join(" -> ", final.Trace)}");
        Console.WriteLine();
    }
}

static async Task WaitUntilAsync(Func<bool> condition)
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
    while (!condition())
        await Task.Delay(10, timeout.Token);
}

static void Check(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

static async Task CheckThrowsAsync<TException>(Func<Task> action) where TException : Exception
{
    try
    {
        await action();
    }
    catch (TException)
    {
        return;
    }

    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
}

static void CheckThrows<TException>(Action action) where TException : Exception
{
    try
    {
        action();
    }
    catch (TException)
    {
        return;
    }

    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
}

internal sealed class AsyncGate
{
    private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task Entered => _entered.Task;

    public async ValueTask PauseAsync()
    {
        _entered.TrySetResult();
        await _release.Task;
    }

    public ValueTask PauseAsync(string _) => PauseAsync();

    public void Release() => _release.TrySetResult();
}

internal sealed class ScenarioResult(string name)
{
    public string Name { get; } = name;
    public List<(string Action, CellSnapshot Snapshot)> Snapshots { get; } = [];
    public bool Passed { get; private set; }
    public Exception? Error { get; private set; }

    public void Capture(string action, ActorCellMachine cell) => Snapshots.Add((action, cell.Snapshot()));

    public ScenarioResult Pass()
    {
        Passed = true;
        return this;
    }

    public ScenarioResult Fail(Exception error)
    {
        Error = error;
        return this;
    }
}
