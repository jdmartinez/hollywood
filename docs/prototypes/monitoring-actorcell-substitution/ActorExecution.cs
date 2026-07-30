#nullable enable

using System.Diagnostics;

namespace MonitoringActorCellSubstitutionPrototype;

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
