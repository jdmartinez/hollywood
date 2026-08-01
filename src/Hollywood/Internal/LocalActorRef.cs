#nullable enable

namespace Hollywood;

internal sealed class LocalActorRef : IActorRef
{
    internal LocalActorRef(string name, ActorCell cell)
    {
        Name = name;
        Cell = cell;
    }

    internal ActorCell Cell { get; }

    public string Name { get; }

    public void Tell(object message)
    {
        ArgumentNullException.ThrowIfNull(message);
        Cell.Send(message, ActorInvocation.CurrentSelf ?? ActorRefs.Nobody);
    }

    public void Tell(object message, IActorRef sender)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(sender);
        Cell.Send(message, sender);
    }
}
