#nullable enable

using System.Diagnostics;

namespace MonitoringActorCellSubstitutionPrototype;

internal sealed class AsyncGate
{
    private readonly TaskCompletionSource _entered = new(
        TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _released = new(
        TaskCreationOptions.RunContinuationsAsynchronously);

    public Task Entered => _entered.Task;

    public async ValueTask PauseAsync()
    {
        _entered.TrySetResult();
        await _released.Task;
    }

    public void Release() => _released.TrySetResult();
}
