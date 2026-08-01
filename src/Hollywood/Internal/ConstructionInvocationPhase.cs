#nullable enable

namespace Hollywood;

internal sealed class ConstructionInvocationPhase : ActorInvocationPhase
{
    internal static ConstructionInvocationPhase Instance { get; } = new();

    private ConstructionInvocationPhase()
    {
    }

    internal override bool AllowsBecome => true;
}
