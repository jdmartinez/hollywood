#nullable enable

using System.Collections.Concurrent;
using System.Threading.Channels;

namespace ActorCellStateMachinePrototype;

internal enum Phase
{
    Starting,
    Recovering,
    Waiting,
    Processing,
    Restarting,
    AwaitingRestartDecision,
    PostStop,
    Discarding,
    Disposing,
    Releasing,
    Done
}
