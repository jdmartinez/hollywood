#nullable enable

namespace Hollywood;

internal sealed class CleanupInvocationPhase : ActorInvocationPhase
{
    internal static CleanupInvocationPhase Instance { get; } = new();

    private CleanupInvocationPhase()
    {
    }

    internal override bool IsCleanup => true;
}
