namespace Hollywood;

/// <summary>
/// An actor reference queues messages without exposing actor state.
/// </summary>
public interface IActorRef
{
    /// <summary>
    /// Gets the actor name.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Queues one message for the actor.
    /// </summary>
    /// <param name="message">The caller supplies this message.</param>
    void Tell(object message);

    /// <summary>
    /// Queues one message for the actor with an explicit sender.
    /// </summary>
    /// <param name="message">The caller supplies this message.</param>
    /// <param name="sender">The caller supplies the message sender.</param>
    void Tell(object message, IActorRef sender);
}
