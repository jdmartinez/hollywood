#nullable enable

using System.Diagnostics;

namespace MonitoringActorCellSubstitutionPrototype;

internal readonly record struct ReceiveOutcome(Exception? Failure)
{
    public bool Failed => Failure is not null;
}
