#nullable enable

using System.Diagnostics;

namespace MonitoringActorCellSubstitutionPrototype;

internal static class ActorExecution
{
    private static readonly AsyncLocal<ActorInvocation?> _current = new(OnInvocationChanged);

    static ActorExecution()
    {
        Activity.CurrentChanged += OnActivityChanged;
    }

    public static IActorRefMachine Sender => RequireValid().Sender;
    public static IActorRefMachine Self => RequireValid().Self;
    public static IActorRefMachine CurrentSender =>
        _current.Value is { IsValid: true } invocation ? invocation.Self : NobodyRef.Instance;

    public static Carrier? CaptureCarrier()
    {
        if (_current.Value is { } invocation)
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
        var previous = _current.Value;
        _current.Value = new ActorInvocation(self, sender, cell, carrier);
        return previous;
    }

    public static void Exit(ActorInvocation? previous)
    {
        if (_current.Value is { } invocation)
            invocation.IsValid = false;
        _current.Value = previous;
    }

    public static void Become() => _ = RequireValid();
    public static void Save() => _ = RequireValid();
    public static void Stop() => _ = RequireValid().Cell.RequestStopAsync();

    private static void OnInvocationChanged(
        AsyncLocalValueChangedArgs<ActorInvocation?> arguments)
    {
        if (arguments.ThreadContextChanged
            && arguments.CurrentValue is { IsValid: false })
        {
            Activity.Current = null;
        }
    }

    private static void OnActivityChanged(
        object? sender,
        ActivityChangedEventArgs arguments)
    {
        var invocation = _current.Value;
        if (invocation is null)
        {
            return;
        }

        if (invocation.IsValid)
        {
            if (arguments.Current is not null)
            {
                invocation.SetLastActivity(arguments.Current);
            }

            return;
        }

        if (arguments.Current is not null
            && invocation.OwnsActivity(arguments.Current))
        {
            Activity.Current = null;
        }
    }

    private static ActorInvocation RequireValid() =>
        _current.Value is { IsValid: true } invocation
            ? invocation
            : throw new InvalidOperationException("Actor work is no longer active.");
}
