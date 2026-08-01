#nullable enable

namespace Hollywood;

internal abstract class ActorInvocationPhase
{
    internal virtual IActorRef Sender => ActorRefs.Nobody;
    internal virtual bool AllowsBecome => false;
    internal virtual bool AllowsStop => false;
    internal virtual bool AllowsUnhandled => false;
    internal virtual bool IsCleanup => false;
}
