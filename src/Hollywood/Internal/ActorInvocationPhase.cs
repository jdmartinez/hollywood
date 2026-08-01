#nullable enable

namespace Hollywood;

internal enum ActorInvocationPhase
{
    Construction,
    Startup,
    Message,
    Cleanup
}
