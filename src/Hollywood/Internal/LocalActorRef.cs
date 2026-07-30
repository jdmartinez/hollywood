#nullable enable

namespace Hollywood;

internal sealed class LocalActorRef(
    string name,
    ActorCell cell) : IActorRef
{
    public string Name { get; } = name;

    public void Tell(object message)
    {
        ArgumentNullException.ThrowIfNull(message);
        cell.Send(message);
    }
}
