#nullable enable

namespace Hollywood.Tests;

internal sealed class ControlledCleanupActor : Actor
{
    private readonly Exception? _failure;
    private readonly CleanupProbe _probe;

    public ControlledCleanupActor(
        CleanupProbe probe,
        Exception? failure = null)
    {
        _probe = probe;
        _failure = failure;
    }

    protected override async ValueTask PostStopAsync()
    {
        _probe.Started.TrySetResult();
        await _probe.Release.Task;
        _probe.Completed.TrySetResult();
        if (_failure is not null)
        {
            throw _failure;
        }
    }
}
