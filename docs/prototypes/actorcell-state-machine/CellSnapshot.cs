#nullable enable

using System.Collections.Concurrent;
using System.Threading.Channels;

namespace ActorCellStateMachinePrototype;

internal sealed record CellSnapshot(
    string Name,
    int Identity,
    Lifecycle Lifecycle,
    Phase Phase,
    int Pending,
    int Accepted,
    int Rejected,
    int Handled,
    int FailedMessages,
    int Discarded,
    int Restarts,
    int Failures,
    string[] Trace);
