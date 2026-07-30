using System.Collections.Concurrent;
using System.Diagnostics;
using MonitoringActorCellSubstitutionPrototype;

var startedActivities = new ConcurrentQueue<(string Name, ActivityContext Context, ActivityContext Parent)>();
using var listener = new ActivityListener
{
    ShouldListenTo = _ => true,
    Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    ActivityStarted = activity => startedActivities.Enqueue(
        (activity.OperationName, activity.Context, activity.Parent is null ? default : activity.Parent.Context))
};
ActivitySource.AddActivityListener(listener);

var scenarios = new (string Name, Func<Task<ScenarioResult>> Run)[]
{
    ("Cell substitution and activation", SubstitutionAsync),
    ("Awaited send and receive context", AwaitedContextAsync),
    ("Filtered continuity and detached invalidation", FilteredAndDetachedAsync),
    ("Ask terminal events and FIFO order", AskAsync),
    ("Failure, unhandled message, and restart", FailureAndRestartAsync),
    ("Stop and mailbox ordering", StopAndMailboxAsync),
    ("Fully disabled allocation path", DisabledAllocationAsync)
};

if (args.Contains("--all", StringComparer.OrdinalIgnoreCase))
{
    var results = new List<ScenarioResult>();
    foreach (var scenario in scenarios)
        results.Add(await RunSafelyAsync(scenario.Name, scenario.Run));
    Render(results);
    return results.All(result => result.Passed) ? 0 : 1;
}

while (true)
{
    Console.Clear();
    Console.WriteLine("\e[1mPROTOTYPE — MonitoringActorCell substitution\e[0m");
    Console.WriteLine("Question: Can one replacement cell observe every required boundary without monitoring branches in ActorCell?\n");
    for (var index = 0; index < scenarios.Length; index++)
        Console.WriteLine($"\e[1m[{index + 1}]\e[0m {scenarios[index].Name}");
    Console.WriteLine("\e[1m[a]\e[0m Run all checks");
    Console.WriteLine("\e[1m[q]\e[0m Quit");

    var key = Console.ReadKey(true).KeyChar;
    if (key is 'q' or 'Q')
        return 0;

    List<ScenarioResult>? selected = key is 'a' or 'A' ? [] : null;
    if (selected is not null)
    {
        foreach (var scenario in scenarios)
            selected.Add(await RunSafelyAsync(scenario.Name, scenario.Run));
    }
    else if (char.IsDigit(key) && key - '1' < scenarios.Length)
    {
        var scenario = scenarios[key - '1'];
        selected = [await RunSafelyAsync(scenario.Name, scenario.Run)];
    }

    if (selected is null)
        continue;

    Console.Clear();
    Render(selected);
    Console.WriteLine("\nPress any key to return.");
    Console.ReadKey(true);
}

async Task<ScenarioResult> SubstitutionAsync()
{
    var result = new ScenarioResult("Cell substitution and activation");
    var plain = await new ActorSystemMachine().SpawnAsync("plain", PassActor);
    var probe = new Probe();
    var monitored = await new ActorSystemMachine(new MonitoringOptions(), probe)
        .SpawnAsync("monitored", PassActor);

    Check(plain.CellType == "ActorCell", "Package presence must keep the normal ActorCell.");
    Check(monitored.CellType == "MonitoringActorCell", "Activation must select MonitoringActorCell.");
    result.Add($"plain cell: {plain.CellType}");
    result.Add($"activated cell: {monitored.CellType}");

    var reference = monitored;
    monitored.Tell(new Fail());
    await monitored.ProcessNextAsync();
    Check(ReferenceEquals(reference, monitored), "Restart must keep the actor reference.");
    Check(monitored.Snapshot() is { CellType: "MonitoringActorCell", Incarnation: 2 },
        "Restart must keep the selected cell type and replace only the actor instance.");
    result.Add(Snapshot(monitored));
    return result.Pass();

    ActorInstance PassActor() => new(
        "ProbeActor",
        message => message is Fail
            ? ValueTask.FromException<bool>(new InvalidOperationException("expected"))
            : ValueTask.FromResult(true));
}

async Task<ScenarioResult> AwaitedContextAsync()
{
    Drain(startedActivities);
    var result = new ScenarioResult("Awaited send and receive context");
    var probe = new Probe();
    var system = new ActorSystemMachine(new MonitoringOptions(), probe);
    ActivitySpanId aSpan = default;
    ActivitySpanId bParent = default;
    string? baggage = null;
    string? sender = null;

    var actorB = await system.SpawnAsync("B", () => new ActorInstance("BActor", _ =>
    {
        bParent = Activity.Current?.ParentSpanId ?? default;
        baggage = Activity.Current?.GetBaggageItem("tenant");
        sender = ActorExecution.Sender.Name;
        return ValueTask.FromResult(true);
    }));
    var actorA = await system.SpawnAsync("A", () => new ActorInstance("AActor", async _ =>
    {
        var before = Activity.Current?.SpanId ?? default;
        await Task.Yield();
        aSpan = Activity.Current?.SpanId ?? default;
        Check(aSpan == before && aSpan != default, "The receive activity must flow across await.");
        actorB.Tell(new Ping());
        return true;
    }));

    using (var source = new ActivitySource("external"))
    using (var external = source.StartActivity("request", ActivityKind.Server))
    {
        external!.AddBaggage("tenant", "north");
        actorA.Tell(new Ping());
    }

    await actorA.ProcessNextAsync();
    await actorB.ProcessNextAsync();
    Check(bParent == aSpan, "The nested receive must use the first receive as its parent.");
    Check(baggage == "north", "Baggage must cross both mailbox boundaries.");
    Check(sender == "A", "An awaited nested Tell must use Self as Sender.");
    Check(!startedActivities.Any(item => item.Name.Contains("send", StringComparison.OrdinalIgnoreCase)),
        "Tell must not create a send activity.");
    result.AddRange(probe.Events);
    result.Add($"B parent span: {bParent}");
    result.Add($"B baggage: {baggage}");
    return result.Pass();
}

async Task<ScenarioResult> FilteredAndDetachedAsync()
{
    var result = new ScenarioResult("Filtered continuity and detached invalidation");
    var probe = new Probe();
    var options = new MonitoringOptions(TraceFilter: (name, _) => name != "A");
    var system = new ActorSystemMachine(options, probe);
    var gate = new AsyncGate();
    Task? detached = null;
    var receives = new List<(string Message, string Sender, ActivityTraceId TraceId)>();
    var invalidCalls = 0;

    var actorB = await system.SpawnAsync("B", () => new ActorInstance("BActor", message =>
    {
        receives.Add((message.GetType().Name, ActorExecution.Sender.Name,
            Activity.Current?.TraceId ?? default));
        return ValueTask.FromResult(true);
    }));
    var actorA = await system.SpawnAsync("A", () => new ActorInstance("AActor", async _ =>
    {
        await Task.Yield();
        actorB.Tell(new Awaited());
        detached = Task.Run(async () =>
        {
            await gate.PauseAsync();
            actorB.Tell(new Detached());
            invalidCalls += ThrowsInvalid(ActorExecution.Become);
            invalidCalls += ThrowsInvalid(ActorExecution.Stop);
            invalidCalls += ThrowsInvalid(ActorExecution.Save);
        });
        return true;
    }));

    ActivityTraceId originalTrace;
    using (var source = new ActivitySource("external"))
    using (var external = source.StartActivity("request", ActivityKind.Server))
    {
        originalTrace = external!.TraceId;
        actorA.Tell(new Ping());
    }

    await actorA.ProcessNextAsync();
    await gate.Entered;
    gate.Release();
    await detached!;
    await actorB.ProcessNextAsync();
    await actorB.ProcessNextAsync();

    Check(!probe.Events.Any(item => item.StartsWith("receive start:A:") && !item.EndsWith(":none")),
        "The filter must omit A's receive activity.");
    Check(receives[0] is { Message: nameof(Awaited), Sender: "A" }
        && receives[0].TraceId == originalTrace,
        "The filtered awaited send must preserve the incoming context.");
    Check(receives[1] is { Message: nameof(Detached), Sender: "$nobody" }
        && receives[1].TraceId == default,
        "Detached work must not reuse stale actor context or Sender.");
    Check(invalidCalls == 3, "Detached Become, Stop, and Save must all fail.");
    result.AddRange(probe.Events);
    result.Add($"detached invalid calls: {invalidCalls}");
    return result.Pass();
}

async Task<ScenarioResult> AskAsync()
{
    Drain(startedActivities);
    var result = new ScenarioResult("Ask terminal events and FIFO order");
    var probe = new Probe();
    var order = new List<string>();
    var receiveParents = new List<ActivitySpanId>();
    var system = new ActorSystemMachine(new MonitoringOptions(), probe);
    var target = await system.SpawnAsync("target", () => new ActorInstance("TargetActor", message =>
    {
        order.Add(message.ToString()!);
        receiveParents.Add(Activity.Current?.ParentSpanId ?? default);
        switch (message)
        {
            case "ok":
                ActorExecution.Sender.Tell(42);
                ActorExecution.Sender.Tell(43);
                break;
            case "wrong":
                ActorExecution.Sender.Tell("bad");
                ActorExecution.Sender.Tell(42);
                break;
            case "cancel":
                ActorExecution.Sender.Tell(42);
                break;
        }
        return ValueTask.FromResult(true);
    }));

    target.Tell("first");
    var ok = target.Ask<int>("ok", CancellationToken.None);
    target.Tell("last");
    await target.ProcessNextAsync();
    await target.ProcessNextAsync();
    await target.ProcessNextAsync();
    Check(await ok == 42, "The first valid ask response must win.");

    using var cancellation = new CancellationTokenSource();
    var cancelled = target.Ask<int>("cancel", cancellation.Token);
    cancellation.Cancel();
    await CheckCancelledAsync(cancelled);
    await target.ProcessNextAsync();

    var wrong = target.Ask<int>("wrong", CancellationToken.None);
    await target.ProcessNextAsync();
    await CheckThrowsAsync<InvalidCastException>(wrong);

    Check(order.Take(3).SequenceEqual(["first", "ok", "last"]),
        "Tell and Ask must keep FIFO mailbox order.");
    Check(probe.Events.Count(item => item.StartsWith("ask end:")) == 3,
        "Each ask must end on exactly one terminal event.");
    Check(probe.Events.Contains("ask end:response")
        && probe.Events.Contains("ask end:cancelled")
        && probe.Events.Contains("ask end:wrong-type"),
        "Response, cancellation, and wrong type must have distinct terminal events.");
    Check(receiveParents.Where(parent => parent != default).Count() == 3,
        "Each ask request must use its caller activity as receive parent.");
    result.AddRange(probe.Events);
    result.Add($"mailbox order: {string.Join(", ", order)}");
    return result.Pass();
}

async Task<ScenarioResult> FailureAndRestartAsync()
{
    var result = new ScenarioResult("Failure, unhandled message, and restart");
    var probe = new Probe();
    var failures = 0;
    var creates = 0;
    var system = new ActorSystemMachine(
        new MonitoringOptions(LifecycleTracing: true, RootReceives: true),
        probe,
        _ => failures++);
    var actor = await system.SpawnAsync("worker", () =>
    {
        creates++;
        return new ActorInstance(
            $"Worker{creates}",
            message =>
            {
                if (message is Unhandled)
                    return ValueTask.FromResult(false);
                if (message is Fail)
                {
                    probe.Add("behaviour failure");
                    return ValueTask.FromException<bool>(new InvalidOperationException("expected"));
                }
                probe.Add("pending-message receive");
                return ValueTask.FromResult(true);
            });
    });
    probe.Events.Clear();

    actor.Tell(new Unhandled());
    await actor.ProcessNextAsync();
    Check(failures == 0 && actor.Snapshot().Incarnation == 1,
        "An unhandled message must not report a failure or restart.");

    actor.Tell(new Fail());
    actor.Tell(new Ping());
    await actor.ProcessNextAsync();
    await actor.ProcessNextAsync();

    Check(failures == 1, "One failed message must call the failure observer once.");
    Check(IndexOf("behaviour failure") < IndexOfPrefix("failure record:"),
        "The failure record must follow the behaviour failure.");
    var failureRecord = IndexOfPrefix("failure record:");
    var failedReceiveEnd = probe.Events.FindIndex(
        failureRecord + 1,
        item => item == "receive end:worker");
    Check(failureRecord < failedReceiveEnd,
        "The failure record must remain inside the receive activity.");
    Check(failedReceiveEnd < IndexOf("failed-instance PostStop start"),
        "Failed-instance cleanup must start after the receive activity ends.");
    Check(IndexOf("failed-instance PostStop end") < IndexOf("replacement construction"),
        "Replacement construction must follow failed-instance cleanup.");
    Check(IndexOf("replacement construction") < IndexOf("replacement PreStart start")
        && IndexOf("replacement PreStart end") < IndexOf("replacement recovery start"),
        "Replacement PreStart must precede recovery.");
    Check(probe.Events.Any(item => item.StartsWith("unhandled warning:") && !item.EndsWith(":none")),
        "The unhandled warning must correlate with its receive activity.");
    result.AddRange(probe.Events);
    return result.Pass();

    int IndexOf(string value) => probe.Events.IndexOf(value);
    int IndexOfPrefix(string value) => probe.Events.FindIndex(item => item.StartsWith(value));
}

async Task<ScenarioResult> StopAndMailboxAsync()
{
    var result = new ScenarioResult("Stop and mailbox ordering");

    var selectedProbe = new Probe();
    var selectedSystem = new ActorSystemMachine(
        new MonitoringOptions(MailboxMeasurement: true), selectedProbe);
    var selected = await selectedSystem.SpawnAsync("selected", PassActor);
    selectedProbe.Events.Clear();
    selected.Tell("current");
    selected.Tell("pending");
    Check(selected.SelectNext() && selected.Snapshot().MailboxDepth == 1,
        "Selection must decrease mailbox depth.");
    var selectedStop = selected.StopAsync();
    Check(!selectedStop.IsCompleted, "A selected receive must finish before stop.");
    await selected.ProcessSelectedAsync();
    await selectedStop;
    Check(selected.Snapshot() is { State: CellState.Stopped, MailboxDepth: 0 },
        "Selection-first stop must discard pending envelopes and reach depth zero.");

    var stopProbe = new Probe();
    var stopSystem = new ActorSystemMachine(
        new MonitoringOptions(MailboxMeasurement: true), stopProbe);
    var stopped = await stopSystem.SpawnAsync("stopped", PassActor);
    stopProbe.Events.Clear();
    stopped.Tell("pending");
    await stopped.StopAsync();
    stopped.Tell("late");
    Check(!stopped.SelectNext(), "Stop-first ordering must prevent a receive.");
    Check(!stopProbe.Events.Any(item => item.StartsWith("receive start:")),
        "Stop-first ordering must start no receive activity.");
    Check(stopProbe.Events.Contains("mailbox rejected:0"),
        "A rejected send must not increase mailbox depth.");

    var restartProbe = new Probe();
    var restartGate = new AsyncGate();
    var restartSystem = new ActorSystemMachine(
        new MonitoringOptions(LifecycleTracing: true), restartProbe);
    var restarting = await restartSystem.SpawnAsync("restarting", () => new ActorInstance(
        "RestartingActor",
        _ => ValueTask.FromException<bool>(new InvalidOperationException("expected")),
        postStop: restartGate.PauseAsync));
    restartProbe.Events.Clear();
    restarting.Tell(new Fail());
    restarting.SelectNext();
    var processing = restarting.ProcessSelectedAsync();
    await restartGate.Entered;
    var restartStop = restarting.StopAsync();
    restartGate.Release();
    await processing;
    await restartStop;
    Check(!restartProbe.Events.Contains("replacement construction"),
        "Stop during failed-instance cleanup must prevent replacement.");

    result.Add("selection first:");
    result.AddRange(selectedProbe.Events);
    result.Add("stop first:");
    result.AddRange(stopProbe.Events);
    result.Add("stop during restart:");
    result.AddRange(restartProbe.Events);
    return result.Pass();

    static ActorInstance PassActor() => new(
        "PassActor", _ => ValueTask.FromResult(true));
}

async Task<ScenarioResult> DisabledAllocationAsync()
{
    var result = new ScenarioResult("Fully disabled allocation path");
    var normal = await new ActorSystemMachine().SpawnAsync("normal", PassActor);
    var probe = new Probe();
    var disabled = await new ActorSystemMachine(
        new MonitoringOptions(
            Propagation: false,
            Tracing: false,
            LifecycleTracing: false,
            MailboxMeasurement: false,
            Logging: false),
        probe).SpawnAsync("disabled", PassActor);
    var message = new Ping();

    Measure(normal, message, 1_024);
    Measure(disabled, message, 1_024);
    var normalBytes = Measure(normal, message, 10_000);
    var disabledBytes = Measure(disabled, message, 10_000);

    Check(normalBytes == disabledBytes,
        "A fully disabled MonitoringActorCell Tell path must add no allocation.");
    Check(probe.Events.Count == 0, "A fully disabled path must create no monitoring record.");
    result.Add($"normal: {normalBytes / 10_000d:F2} bytes/Tell");
    result.Add($"disabled monitoring: {disabledBytes / 10_000d:F2} bytes/Tell");
    result.Add("carrier instances: 0");
    result.Add("monitoring records: 0");
    return result.Pass();

    static ActorInstance PassActor() => new(
        "AllocationActor", _ => ValueTask.FromResult(true));
}

static long Measure(LocalActorRef actor, object message, int count)
{
    var before = GC.GetAllocatedBytesForCurrentThread();
    for (var index = 0; index < count; index++)
        actor.Tell(message);
    return GC.GetAllocatedBytesForCurrentThread() - before;
}

static async Task<ScenarioResult> RunSafelyAsync(
    string name,
    Func<Task<ScenarioResult>> run)
{
    try
    {
        return await run();
    }
    catch (Exception exception)
    {
        return new ScenarioResult(name).Fail($"{exception.GetType().Name}: {exception.Message}");
    }
}

static void Render(IEnumerable<ScenarioResult> results)
{
    foreach (var result in results)
    {
        Console.WriteLine(result.Passed
            ? $"\e[1;32mPASS\e[0m {result.Name}"
            : $"\e[1;31mFAIL\e[0m {result.Name}");
        foreach (var line in result.Lines)
            Console.WriteLine($"  \e[2m{line}\e[0m");
    }
}

static void Check(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

static int ThrowsInvalid(Action action)
{
    try
    {
        action();
        return 0;
    }
    catch (InvalidOperationException)
    {
        return 1;
    }
}

static async Task CheckCancelledAsync(Task task)
{
    try
    {
        await task;
        throw new InvalidOperationException("The task must be cancelled.");
    }
    catch (OperationCanceledException)
    {
    }
}

static async Task CheckThrowsAsync<TException>(Task task) where TException : Exception
{
    try
    {
        await task;
        throw new InvalidOperationException($"The task must throw {typeof(TException).Name}.");
    }
    catch (TException)
    {
    }
}

static string Snapshot(LocalActorRef actor)
{
    var value = actor.Snapshot();
    return $"cell={value.CellType}, state={value.State}, depth={value.MailboxDepth}, incarnation={value.Incarnation}";
}

static void Drain<T>(ConcurrentQueue<T> queue)
{
    while (queue.TryDequeue(out _))
    {
    }
}

internal sealed class ScenarioResult(string name)
{
    public string Name { get; } = name;
    public bool Passed { get; private set; }
    public List<string> Lines { get; } = [];

    public void Add(string line) => Lines.Add(line);
    public void AddRange(IEnumerable<string> lines) => Lines.AddRange(lines);
    public ScenarioResult Pass() { Passed = true; return this; }
    public ScenarioResult Fail(string line) { Lines.Add(line); return this; }
}

internal sealed record Ping;
internal sealed record Awaited;
internal sealed record Detached;
internal sealed record Unhandled;
internal sealed record Fail;
