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

    private sealed class NobodyActorRef : IActorRef
    {
        public string Name => "$nobody";

        public void Tell(object message)
        {
            ArgumentNullException.ThrowIfNull(message);
        }
    }
}
