#nullable enable

using System.Diagnostics;

namespace Hollywood;

internal sealed class ActorInvocation(
    ActorCell cell,
    Actor? actor,
    ActorInvocationPhase phase)
{
    private static readonly AsyncLocal<ActorInvocation?> _ambient = new(OnInvocationChanged);
    private bool _isValid = true;
    private bool _unhandledReported;
    private readonly Activity? _entryActivity = Activity.Current;
    private Activity? _lastActivity = Activity.Current;

    static ActorInvocation()
    {
        Activity.CurrentChanged += OnActivityChanged;
    }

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
            || !ReferenceEquals(invocation.Actor, actor)
            || invocation.Phase != ActorInvocationPhase.Message)
        {
            return ActorRefs.Nobody;
        }

        return invocation.Cell.CurrentSender;
    }

    internal static bool IsCurrent(ActorCell cell) =>
        _ambient.Value is { IsValid: true } invocation
        && ReferenceEquals(invocation.Cell, cell);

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

    internal static void RequestStop(Actor actor)
    {
        var invocation = _ambient.Value;
        if (invocation is null
            || !invocation.IsValid
            || !ReferenceEquals(invocation.Actor, actor))
        {
            throw new InvalidOperationException(
                "Stop can only run during active actor work.");
        }

        if (invocation.Phase == ActorInvocationPhase.Cleanup)
        {
            return;
        }

        if (invocation.Phase != ActorInvocationPhase.Message)
        {
            throw new InvalidOperationException(
                "Stop can only run during message handling.");
        }

        invocation.Cell.RequestStop();
    }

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
        var invocation = _ambient.Value;
        if (invocation is null)
        {
            return;
        }

        if (invocation.IsValid)
        {
            if (arguments.Current is not null)
            {
                invocation._lastActivity = arguments.Current;
            }

            return;
        }

        if (arguments.Current is not null
            && invocation.OwnsActivity(arguments.Current))
        {
            Activity.Current = null;
        }
    }

    private bool OwnsActivity(Activity activity)
    {
        for (var current = activity; current is not null; current = current.Parent)
        {
            if (ReferenceEquals(current, _entryActivity)
                || ReferenceEquals(current, _lastActivity))
            {
                return true;
            }
        }

        return false;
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
            current._isValid = false;
            _ambient.Value = previous;
        }
    }

    internal bool IsValid => _isValid;
}
