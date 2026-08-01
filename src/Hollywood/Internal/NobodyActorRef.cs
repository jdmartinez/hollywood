#nullable enable

namespace Hollywood;

internal sealed class NobodyActorRef : IActorRef
{
    public string Name => "$nobody";

    public void Tell(object message)
    {
        ArgumentNullException.ThrowIfNull(message);
    }
}
