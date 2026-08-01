#nullable enable

namespace Hollywood;

internal sealed class StartupInvocationPhase : ActorInvocationPhase
{
    internal static StartupInvocationPhase Instance { get; } = new();

    private StartupInvocationPhase()
    {
    }

    internal override bool AllowsBecome => true;
}
