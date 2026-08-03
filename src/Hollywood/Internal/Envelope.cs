#nullable enable

namespace Hollywood;

internal readonly record struct Envelope
{
    internal Envelope(object message, IActorRef sender)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(sender);
        Message = message;
        Sender = sender;
    }

    internal object Message { get; }
    internal IActorRef Sender { get; }
}
