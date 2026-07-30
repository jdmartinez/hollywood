#nullable enable

using System.Diagnostics;

namespace MonitoringActorCellSubstitutionPrototype;

internal sealed class ActorSystemMachine(
    MonitoringOptions? monitoring = null,
    Probe? probe = null,
    Action<Exception>? onFailure = null)
{
    public async Task<LocalActorRef> SpawnAsync(string name, Func<ActorInstance> factory)
    {
        ActorCell cell = monitoring is null
            ? new ActorCell(factory, onFailure)
            : new MonitoringActorCell(factory, monitoring, probe ?? new Probe(), onFailure);
        var reference = new LocalActorRef(name, cell);
        cell.Attach(reference);
        await cell.StartAsync();
        return reference;
    }
}
