#nullable enable

using System.Diagnostics;

namespace MonitoringActorCellSubstitutionPrototype;

internal sealed class LocalActorRef(string name, ActorCell cell) : IActorRefMachine
{
    public string Name { get; } = name;
    public string CellType => cell.GetType().Name;
    public CellSnapshot Snapshot() => cell.Snapshot();
    public bool SelectNext() => cell.SelectNext();
    public Task ProcessSelectedAsync() => cell.ProcessSelectedAsync();
    public Task ProcessNextAsync() => cell.ProcessNextAsync();
    public Task StopAsync() => cell.RequestStopAsync();

    public void Tell(object message) =>
        cell.Enqueue(message, ActorExecution.CurrentSender);

    public void Tell(object message, IActorRefMachine sender) =>
        cell.Enqueue(message, sender);

    public Task<T> Ask<T>(object message, CancellationToken cancellationToken) =>
        cell.Ask<T>(message, cancellationToken);
}
