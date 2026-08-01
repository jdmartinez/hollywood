#nullable enable

namespace Hollywood;

internal sealed class MessageInvocationPhase : ActorInvocationPhase
{
    internal MessageInvocationPhase(IActorRef sender)
    {
        ArgumentNullException.ThrowIfNull(sender);
        Sender = sender;
    }

    internal override IActorRef Sender { get; }
    internal override bool AllowsBecome => true;
    internal override bool AllowsStop => true;
    internal override bool AllowsUnhandled => true;
}
