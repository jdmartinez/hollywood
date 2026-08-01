#nullable enable

namespace Hollywood;

internal sealed class ActorInvocation(
    Actor actor,
    ActorInvocationPhase phase)
{
    private static readonly AsyncLocal<ActorInvocation?> _ambient = new();
    private bool _isValid = true;
    private bool _unhandledReported;

    internal Actor Actor { get; } = actor;
    internal ActorInvocationPhase Phase { get; } = phase;

    internal static bool CanBecome(Actor actor)
    {
        var invocation = _ambient.Value;
        if (invocation is null
            || !invocation.IsValid
            || !ReferenceEquals(invocation.Actor, actor))
        {
            throw new InvalidOperationException(
                "Become can only run during active actor work.");
        }

        return invocation.Phase != ActorInvocationPhase.Cleanup;
    }

    internal static ActorInvocation RequireMessage(Actor actor)
    {
        var invocation = _ambient.Value;
        if (invocation is null
            || !invocation.IsValid
            || !ReferenceEquals(invocation.Actor, actor)
            || invocation.Phase != ActorInvocationPhase.Message)
        {
            throw new InvalidOperationException(
                "Unhandled can only run during message handling.");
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
        Actor actor,
        ActorInvocationPhase phase)
    {
        var previous = _ambient.Value;
        var current = new ActorInvocation(actor, phase);
        _ambient.Value = current;
        return new Scope(current, previous);
    }

    internal readonly struct Scope(
        ActorInvocation current,
        ActorInvocation? previous) : IDisposable
    {
        public void Dispose()
        {
            current._isValid = false;
            _ambient.Value = previous;
        }
    }

    private bool IsValid => _isValid;
}
