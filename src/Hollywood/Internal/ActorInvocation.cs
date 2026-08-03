#nullable enable

namespace Hollywood;

internal sealed class ActorInvocation(
    ActorCell cell,
    Actor? actor,
    ActorInvocationPhase phase)
{
    private static readonly AsyncLocal<ActorInvocation?> _ambient = new();
    private readonly ActorInvocationToken _token = new();
    private bool _unhandledReported;

    internal ActorCell Cell { get; } = cell;
    internal Actor? Actor { get; } = actor;
    internal ActorInvocationPhase Phase { get; } = phase;

    internal static ActorInvocation? Current => _ambient.Value;

    internal static IActorRef? CurrentSelf =>
        _ambient.Value is { IsValid: true } invocation
            ? invocation.Cell.Self
            : null;

    internal static IActorRef CurrentSender(Actor actor)
    {
        var invocation = _ambient.Value;
        if (invocation is null
            || !invocation.IsValid
            || !ReferenceEquals(invocation.Actor, actor))
        {
            return ActorRefs.Nobody;
        }

        return invocation.Phase.Sender;
    }

    internal static bool IsCurrent(ActorCell cell) =>
        _ambient.Value is { IsValid: true } invocation
        && ReferenceEquals(invocation.Cell, cell);

    internal static bool CanBecome(Actor actor)
    {
        var invocation = RequireActor(actor, "Become");
        return invocation.Phase.AllowsBecome;
    }

    internal static ActorInvocation RequireMessage(Actor actor)
    {
        var invocation = RequireActor(actor, "Unhandled");
        if (!invocation.Phase.AllowsUnhandled)
        {
            throw new InvalidOperationException(
                "Unhandled can only run during message handling.");
        }

        return invocation;
    }

    internal static void RequestStop(Actor actor)
    {
        var invocation = RequireActor(actor, "Stop");
        if (invocation.Phase.IsCleanup)
        {
            return;
        }

        if (!invocation.Phase.AllowsStop)
        {
            throw new InvalidOperationException(
                "Stop can only run during message handling.");
        }

        invocation.Cell.RequestStop();
    }

    private static ActorInvocation RequireActor(Actor actor, string operation)
    {
        var invocation = _ambient.Value;
        if (invocation is null
            || !invocation.IsValid
            || !ReferenceEquals(invocation.Actor, actor))
        {
            throw new InvalidOperationException(
                $"{operation} can only run during active actor work.");
        }

        return invocation;
    }

    internal bool TryMarkUnhandled()
    {
        if (_unhandledReported)
        {
            return false;
        }

        _unhandledReported = true;
        return true;
    }

    internal static Scope Enter(
        ActorCell cell,
        Actor? actor,
        ActorInvocationPhase phase)
    {
        var previous = _ambient.Value;
        var current = new ActorInvocation(cell, actor, phase);
        _ambient.Value = current;
        return new Scope(current, previous);
    }

    internal readonly struct Scope(
        ActorInvocation current,
        ActorInvocation? previous) : IDisposable
    {
        public void Dispose()
        {
            current._token.Invalidate();
            _ambient.Value = previous;
        }
    }

    internal bool IsValid => _token.IsValid;
}
