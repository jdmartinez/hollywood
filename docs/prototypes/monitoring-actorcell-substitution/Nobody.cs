#nullable enable

using System.Diagnostics;

namespace MonitoringActorCellSubstitutionPrototype;

internal sealed class Nobody : IActorRefMachine
{
    public string Name => "$nobody";
    public void Tell(object message) { }
    public void Tell(object message, IActorRefMachine sender) { }
    public Task<T> Ask<T>(object message, CancellationToken cancellationToken) =>
        Task.Delay(Timeout.Infinite, cancellationToken).ContinueWith(
            static _ => default(T)!,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
}
