#nullable enable

using System.Diagnostics;

namespace MonitoringActorCellSubstitutionPrototype;

internal sealed class Probe
{
    public List<string> Events { get; } = [];

    public void Add(string value) => Events.Add(value);
}
