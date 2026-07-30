#nullable enable

using System.Collections.Concurrent;
using System.Threading.Channels;

namespace ActorCellStateMachinePrototype;

internal enum Lifecycle
{
    Accepting,
    Stopping,
    Stopped
}
