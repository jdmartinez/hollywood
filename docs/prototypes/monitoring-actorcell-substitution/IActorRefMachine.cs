#nullable enable

using System.Diagnostics;

namespace MonitoringActorCellSubstitutionPrototype;

internal interface IActorRefMachine
{
    string Name { get; }
    void Tell(object message);
    void Tell(object message, IActorRefMachine sender);
    Task<T> Ask<T>(object message, CancellationToken cancellationToken);
}
