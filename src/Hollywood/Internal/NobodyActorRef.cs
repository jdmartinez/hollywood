#nullable enable

namespace Hollywood;

internal sealed class NobodyActorRef : IActorRef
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
