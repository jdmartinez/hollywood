#nullable enable

namespace Hollywood.Tests;

internal sealed class ControlledCleanupActor : Actor
{
    private readonly CleanupProbe _probe;

    public ControlledCleanupActor(CleanupProbe probe)
    {
        _probe = probe;
    }

    protected override async ValueTask PostStopAsync()
    {
        _probe.Started.TrySetResult();
        await _probe.Release.Task;
        _probe.Completed.TrySetResult();
    }
}
