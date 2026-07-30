#nullable enable

using System.Diagnostics;

namespace MonitoringActorCellSubstitutionPrototype;

internal sealed record CellSnapshot(
    string CellType,
    CellState State,
    int MailboxDepth,
    bool HasSelectedMessage,
    int Incarnation);
