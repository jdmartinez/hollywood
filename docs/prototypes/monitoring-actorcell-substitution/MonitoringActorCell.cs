#nullable enable

using System.Diagnostics;

namespace MonitoringActorCellSubstitutionPrototype;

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
}
