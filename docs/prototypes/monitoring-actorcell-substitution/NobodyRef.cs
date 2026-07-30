#nullable enable

using System.Diagnostics;

namespace MonitoringActorCellSubstitutionPrototype;

internal static class NobodyRef
{
    public static IActorRefMachine Instance { get; } = new Nobody();
}
