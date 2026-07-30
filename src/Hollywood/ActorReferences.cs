#nullable enable

namespace Hollywood;

/// <summary>
/// Provides an opaque reference to an actor.
/// </summary>
public interface IActorRef
{
    /// <summary>
    /// Gets the actor name.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Queues a message with the current actor as its sender.
    /// </summary>
    /// <param name="message">The message.</param>
    void Tell(object message);

    /// <summary>
    /// Queues a message with an explicit sender.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="sender">The sender.</param>
    void Tell(object message, IActorRef sender);
}

/// <summary>
/// Provides special actor references.
/// </summary>
public static class ActorRefs
{
    /// <summary>
    /// Gets the actor reference that discards all messages.
    /// </summary>
    public static IActorRef Nobody { get; } = new NobodyActorRef();

    private sealed class NobodyActorRef : IActorRef
    {
        public string Name => "$nobody";

        public void Tell(object message)
        {
            ArgumentNullException.ThrowIfNull(message);
        }

        public void Tell(object message, IActorRef sender)
        {
            ArgumentNullException.ThrowIfNull(message);
            ArgumentNullException.ThrowIfNull(sender);
        }
    }
}

internal sealed class LocalActorRef(
    string name,
    ActorCell cell) : IActorRef
{
    public string Name { get; } = name;

    public void Tell(object message)
    {
        ArgumentNullException.ThrowIfNull(message);
        cell.Send(message, ActorInvocation.ImplicitSender);
    }

    public void Tell(object message, IActorRef sender)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(sender);
        cell.Send(message, sender);
    }
}
