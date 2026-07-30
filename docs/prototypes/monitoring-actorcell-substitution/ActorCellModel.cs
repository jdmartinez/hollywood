using System.Diagnostics;

namespace MonitoringActorCellSubstitutionPrototype;

internal sealed record MonitoringOptions(
    bool Propagation = true,
    bool Tracing = true,
    bool LifecycleTracing = false,
    bool MailboxMeasurement = false,
    bool Logging = true,
    bool RootReceives = false,
    Func<string, Type, bool>? TraceFilter = null);

internal sealed class Probe
{
    public List<string> Events { get; } = [];

    public void Add(string value) => Events.Add(value);
}

internal sealed record Carrier(
    ActivityContext Context,
    KeyValuePair<string, string?>[] Baggage);

internal class Envelope(object message, IActorRefMachine sender)
{
    public object Message { get; } = message;
    public IActorRefMachine Sender { get; } = sender;
}

internal sealed class MonitoredEnvelope(
    object message,
    IActorRefMachine sender,
    Carrier carrier) : Envelope(message, sender)
{
    public Carrier Carrier { get; } = carrier;
}

internal interface IActorRefMachine
{
    string Name { get; }
    void Tell(object message);
    void Tell(object message, IActorRefMachine sender);
    Task<T> Ask<T>(object message, CancellationToken cancellationToken);
}

internal static class NobodyRef
{
    public static IActorRefMachine Instance { get; } = new Nobody();

    private sealed class Nobody : IActorRefMachine
    {
        public string Name => "$nobody";
        public void Tell(object message) { }
        public void Tell(object message, IActorRefMachine sender) { }
        public Task<T> Ask<T>(object message, CancellationToken cancellationToken) =>
            Task.Delay(Timeout.Infinite, cancellationToken).ContinueWith(
                static _ => default(T)!,
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
    }
}

internal sealed class ActorInstance(
    string typeName,
    Func<object, ValueTask<bool>> receive,
    Func<ValueTask>? preStart = null,
    Func<ValueTask>? recover = null,
    Func<ValueTask>? postStop = null)
{
    public string TypeName { get; } = typeName;
    public Func<object, ValueTask<bool>> Receive { get; } = receive;
    public Func<ValueTask> PreStart { get; } = preStart ?? (() => ValueTask.CompletedTask);
    public Func<ValueTask> Recover { get; } = recover ?? (() => ValueTask.CompletedTask);
    public Func<ValueTask> PostStop { get; } = postStop ?? (() => ValueTask.CompletedTask);
}

internal enum CellState
{
    Accepting,
    Stopping,
    Stopped
}

internal sealed record CellSnapshot(
    string CellType,
    CellState State,
    int MailboxDepth,
    bool HasSelectedMessage,
    int Incarnation);

internal sealed class LocalActorRef(string name, ActorCell cell) : IActorRefMachine
{
    public string Name { get; } = name;
    public string CellType => cell.GetType().Name;
    public CellSnapshot Snapshot() => cell.Snapshot();
    public bool SelectNext() => cell.SelectNext();
    public Task ProcessSelectedAsync() => cell.ProcessSelectedAsync();
    public Task ProcessNextAsync() => cell.ProcessNextAsync();
    public Task StopAsync() => cell.RequestStopAsync();

    public void Tell(object message) =>
        cell.Enqueue(message, ActorExecution.CurrentSender);

    public void Tell(object message, IActorRefMachine sender) =>
        cell.Enqueue(message, sender);

    public Task<T> Ask<T>(object message, CancellationToken cancellationToken) =>
        cell.Ask<T>(message, cancellationToken);
}

internal sealed class ActorInvocation(
    LocalActorRef self,
    IActorRefMachine sender,
    ActorCell cell,
    Carrier? carrier)
{
    public LocalActorRef Self { get; } = self;
    public IActorRefMachine Sender { get; } = sender;
    public ActorCell Cell { get; } = cell;
    public Carrier? Carrier { get; } = carrier;
    public bool IsValid { get; set; } = true;
}

internal static class ActorExecution
{
    private static readonly AsyncLocal<ActorInvocation?> Current = new();

    public static IActorRefMachine Sender => RequireValid().Sender;
    public static IActorRefMachine Self => RequireValid().Self;
    public static IActorRefMachine CurrentSender =>
        Current.Value is { IsValid: true } invocation ? invocation.Self : NobodyRef.Instance;

    public static Carrier? CaptureCarrier()
    {
        if (Current.Value is { } invocation)
            return invocation.IsValid ? invocation.Carrier : null;

        return Activity.Current is { } activity
            ? new Carrier(activity.Context, activity.Baggage.ToArray())
            : null;
    }

    public static ActorInvocation? Enter(
        LocalActorRef self,
        IActorRefMachine sender,
        ActorCell cell,
        Carrier? carrier)
    {
        var previous = Current.Value;
        Current.Value = new ActorInvocation(self, sender, cell, carrier);
        return previous;
    }

    public static void Exit(ActorInvocation? previous)
    {
        if (Current.Value is { } invocation)
            invocation.IsValid = false;
        Current.Value = previous;
    }

    public static void Become() => _ = RequireValid();
    public static void Save() => _ = RequireValid();
    public static void Stop() => _ = RequireValid().Cell.RequestStopAsync();

    private static ActorInvocation RequireValid() =>
        Current.Value is { IsValid: true } invocation
            ? invocation
            : throw new InvalidOperationException("Actor work is no longer active.");
}

internal readonly record struct ReceiveOutcome(Exception? Failure)
{
    public bool Failed => Failure is not null;
}

internal class ActorCell
{
    private readonly Queue<Envelope> _mailbox = new();
    private readonly Func<ActorInstance> _factory;
    private readonly Action<Exception>? _onFailure;
    private readonly TaskCompletionSource _stopped = new(
        TaskCreationOptions.RunContinuationsAsynchronously);
    private ActorInstance _actor;
    private LocalActorRef? _self;
    private Envelope? _selected;
    private bool _actorCleaned;
    private Task? _finalStop;
    private int _incarnation = 1;

    public ActorCell(Func<ActorInstance> factory, Action<Exception>? onFailure = null)
    {
        _factory = factory;
        _onFailure = onFailure;
        _actor = factory();
    }

    protected LocalActorRef Self => _self!;
    protected ActorInstance Actor => _actor;
    protected CellState State { get; private set; } = CellState.Accepting;

    public void Attach(LocalActorRef self) => _self = self;

    public async Task StartAsync()
    {
        await InvokeLifecycleAsync("initial PreStart", _actor.PreStart);
        await InvokeLifecycleAsync("initial recovery", _actor.Recover);
    }

    public CellSnapshot Snapshot() => new(
        GetType().Name,
        State,
        _mailbox.Count,
        _selected is not null,
        _incarnation);

    public bool Enqueue(object message, IActorRefMachine sender)
    {
        if (State is not CellState.Accepting)
        {
            ObserveMailbox("rejected", _mailbox.Count);
            return false;
        }

        _mailbox.Enqueue(CreateEnvelope(message, sender));
        ObserveMailbox("enqueued", _mailbox.Count);
        return true;
    }

    public virtual Task<T> Ask<T>(object message, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<T>(cancellationToken);

        var reply = new ReplyRef<T>(cancellationToken);
        Enqueue(message, reply);
        return reply.Task;
    }

    protected virtual Envelope CreateEnvelope(object message, IActorRefMachine sender) =>
        new(message, sender);

    public bool SelectNext()
    {
        if (State is not CellState.Accepting || _selected is not null || _mailbox.Count == 0)
            return false;

        _selected = _mailbox.Dequeue();
        ObserveMailbox("selected", _mailbox.Count);
        return true;
    }

    public async Task ProcessNextAsync()
    {
        if (SelectNext())
            await ProcessSelectedAsync();
    }

    public async Task ProcessSelectedAsync()
    {
        if (_selected is null)
            return;

        var envelope = _selected;
        var outcome = await InvokeReceiveAsync(envelope);
        if (outcome.Failed)
            await RestartAsync();

        _selected = null;
        if (State is CellState.Stopping)
            await FinalStopAsync();
    }

    protected virtual async ValueTask<ReceiveOutcome> InvokeReceiveAsync(Envelope envelope)
    {
        var previous = ActorExecution.Enter(Self, envelope.Sender, this, null);
        try
        {
            if (!await _actor.Receive(envelope.Message))
                ReportUnhandled(envelope);
            return new ReceiveOutcome(null);
        }
        catch (Exception exception)
        {
            ReportFailure(exception);
            return new ReceiveOutcome(exception);
        }
        finally
        {
            ActorExecution.Exit(previous);
        }
    }

    protected virtual void ReportFailure(Exception exception) => _onFailure?.Invoke(exception);
    protected virtual void ReportUnhandled(Envelope envelope) { }
    protected virtual void ObserveMailbox(string operation, int depth) { }

    protected virtual ValueTask InvokeLifecycleAsync(string phase, Func<ValueTask> action) =>
        action();

    private async Task RestartAsync()
    {
        await InvokeLifecycleAsync("failed-instance PostStop", _actor.PostStop);
        _actorCleaned = true;
        if (State is not CellState.Accepting)
            return;

        _actor = _factory();
        _actorCleaned = false;
        _incarnation++;
        ActorCreated("replacement construction");
        await InvokeLifecycleAsync("replacement PreStart", _actor.PreStart);
        await InvokeLifecycleAsync("replacement recovery", _actor.Recover);
    }

    protected virtual void ActorCreated(string operation) { }

    public Task RequestStopAsync()
    {
        if (State is CellState.Stopped)
            return Task.CompletedTask;
        if (State is CellState.Stopping)
            return _stopped.Task;

        State = CellState.Stopping;
        ObserveMailbox("input closed", _mailbox.Count);
        if (_selected is null)
            _finalStop = FinalStopAsync();
        return _stopped.Task;
    }

    private async Task FinalStopAsync()
    {
        if (!_actorCleaned)
            await InvokeLifecycleAsync("final PostStop", _actor.PostStop);

        while (_mailbox.TryDequeue(out _))
            ObserveMailbox("discarded", _mailbox.Count);

        State = CellState.Stopped;
        ObserveMailbox("stopped", 0);
        _stopped.TrySetResult();
    }

    private sealed class ReplyRef<T> : IActorRefMachine
    {
        private readonly TaskCompletionSource<T> _completion = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly CancellationTokenRegistration _registration;
        private int _settled;

        public ReplyRef(CancellationToken cancellationToken)
        {
            if (cancellationToken.CanBeCanceled)
                _registration = cancellationToken.Register(() => SetCancelled(cancellationToken));
        }

        public string Name => "$ask";
        public Task<T> Task => _completion.Task;
        public void Tell(object message) => Set(message);
        public void Tell(object message, IActorRefMachine sender) => Set(message);
        public Task<TResponse> Ask<TResponse>(object message, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        private void Set(object message)
        {
            if (Interlocked.Exchange(ref _settled, 1) != 0)
                return;

            if (message is T value)
                _completion.TrySetResult(value);
            else
                _completion.TrySetException(new InvalidCastException());
            _registration.Dispose();
        }

        private void SetCancelled(CancellationToken cancellationToken)
        {
            if (Interlocked.Exchange(ref _settled, 1) != 0)
                return;
            _completion.TrySetCanceled(cancellationToken);
        }
    }
}

internal sealed class MonitoringActorCell : ActorCell
{
    private static readonly ActivitySource Source = new("Hollywood");
    private readonly MonitoringOptions _options;
    private readonly Probe _probe;

    public MonitoringActorCell(
        Func<ActorInstance> factory,
        MonitoringOptions options,
        Probe probe,
        Action<Exception>? onFailure = null) : base(factory, onFailure)
    {
        _options = options;
        _probe = probe;
    }

    protected override Envelope CreateEnvelope(object message, IActorRefMachine sender)
    {
        if (!_options.Propagation || ActorExecution.CaptureCarrier() is not { } carrier)
            return base.CreateEnvelope(message, sender);

        return new MonitoredEnvelope(message, sender, carrier);
    }

    protected override async ValueTask<ReceiveOutcome> InvokeReceiveAsync(Envelope envelope)
    {
        var incoming = (envelope as MonitoredEnvelope)?.Carrier;
        var trace = _options.Tracing
            && (_options.TraceFilter?.Invoke(Self.Name, envelope.Message.GetType()) ?? true)
            && (incoming is not null || _options.RootReceives);
        using var activity = trace
            ? Source.StartActivity(
                "actor receive",
                ActivityKind.Consumer,
                incoming?.Context ?? default)
            : null;

        if (activity is not null && incoming is not null)
            foreach (var item in incoming.Baggage)
                activity.AddBaggage(item.Key, item.Value);

        var carrier = activity is not null
            ? new Carrier(activity.Context, activity.Baggage.ToArray())
            : incoming;
        var previous = ActorExecution.Enter(Self, envelope.Sender, this, carrier);
        if (_options.Tracing)
            _probe.Add($"receive start:{Self.Name}:{activity?.TraceId.ToString() ?? "none"}");
        try
        {
            if (!await Actor.Receive(envelope.Message))
                ReportUnhandled(envelope);
            return new ReceiveOutcome(null);
        }
        catch (Exception exception)
        {
            ReportFailure(exception);
            return new ReceiveOutcome(exception);
        }
        finally
        {
            ActorExecution.Exit(previous);
            if (_options.Tracing)
                _probe.Add($"receive end:{Self.Name}");
        }
    }

    protected override void ReportFailure(Exception exception)
    {
        if (_options.Logging)
            _probe.Add($"failure record:{Activity.Current?.TraceId.ToString() ?? "none"}");
        base.ReportFailure(exception);
    }

    protected override void ReportUnhandled(Envelope envelope)
    {
        if (_options.Logging)
            _probe.Add($"unhandled warning:{Activity.Current?.TraceId.ToString() ?? "none"}");
    }

    protected override void ObserveMailbox(string operation, int depth)
    {
        if (_options.MailboxMeasurement)
            _probe.Add($"mailbox {operation}:{depth}");
    }

    protected override async ValueTask InvokeLifecycleAsync(string phase, Func<ValueTask> action)
    {
        if (!_options.LifecycleTracing)
        {
            await action();
            return;
        }

        using var activity = Source.StartActivity($"actor {phase}", ActivityKind.Internal);
        _probe.Add($"{phase} start");
        await action();
        _probe.Add($"{phase} end");
    }

    protected override void ActorCreated(string operation) => _probe.Add(operation);

    public override Task<T> Ask<T>(object message, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<T>(cancellationToken);

        var prior = Activity.Current;
        var activity = _options.Tracing
            ? Source.StartActivity("actor ask", ActivityKind.Internal)
            : null;
        var reply = new MonitoringReplyRef<T>(cancellationToken, activity, _probe);
        Enqueue(message, reply);
        Activity.Current = prior;
        return reply.Task;
    }

    private sealed class MonitoringReplyRef<T> : IActorRefMachine
    {
        private readonly TaskCompletionSource<T> _completion = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Activity? _activity;
        private readonly Probe _probe;
        private readonly CancellationTokenRegistration _registration;
        private int _settled;

        public MonitoringReplyRef(
            CancellationToken cancellationToken,
            Activity? activity,
            Probe probe)
        {
            _activity = activity;
            _probe = probe;
            if (cancellationToken.CanBeCanceled)
                _registration = cancellationToken.Register(
                    () => Cancel(cancellationToken));
        }

        public string Name => "$ask";
        public Task<T> Task => _completion.Task;

        public void Tell(object message) => Set(message);
        public void Tell(object message, IActorRefMachine sender) => Set(message);
        public Task<TResponse> Ask<TResponse>(object message, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        private void Set(object message)
        {
            if (Interlocked.Exchange(ref _settled, 1) != 0)
                return;

            var result = message is T ? "response" : "wrong-type";
            if (message is T value)
                _completion.TrySetResult(value);
            else
                _completion.TrySetException(new InvalidCastException());
            End(result);
            _registration.Dispose();
        }

        private void Cancel(CancellationToken cancellationToken)
        {
            if (Interlocked.Exchange(ref _settled, 1) != 0)
                return;
            _completion.TrySetCanceled(cancellationToken);
            End("cancelled");
        }

        private void End(string result)
        {
            _activity?.Stop();
            _probe.Add($"ask end:{result}");
        }
    }
}

internal sealed class ActorSystemMachine(
    MonitoringOptions? monitoring = null,
    Probe? probe = null,
    Action<Exception>? onFailure = null)
{
    public async Task<LocalActorRef> SpawnAsync(string name, Func<ActorInstance> factory)
    {
        ActorCell cell = monitoring is null
            ? new ActorCell(factory, onFailure)
            : new MonitoringActorCell(factory, monitoring, probe ?? new Probe(), onFailure);
        var reference = new LocalActorRef(name, cell);
        cell.Attach(reference);
        await cell.StartAsync();
        return reference;
    }
}

internal sealed class AsyncGate
{
    private readonly TaskCompletionSource _entered = new(
        TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _released = new(
        TaskCreationOptions.RunContinuationsAsynchronously);

    public Task Entered => _entered.Task;

    public async ValueTask PauseAsync()
    {
        _entered.TrySetResult();
        await _released.Task;
    }

    public void Release() => _released.TrySetResult();
}
