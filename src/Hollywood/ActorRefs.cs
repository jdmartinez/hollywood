#nullable enable

namespace Hollywood;

/// <summary>
/// Provides special actor references.
/// </summary>
public static class ActorRefs
{
    /// <summary>
    /// Gets a reference that discards messages.
    /// </summary>
    public static IActorRef Nobody { get; } = new NobodyActorRef();

}
