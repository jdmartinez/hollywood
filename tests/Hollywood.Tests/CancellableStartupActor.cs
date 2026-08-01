#nullable enable

namespace Hollywood.Tests;

internal sealed class CancellableStartupActor : Actor
{
    private readonly TaskCompletionSource _cleanupCompleted;

    public CancellableStartupActor(TaskCompletionSource cleanupCompleted)
    {
        _cleanupCompleted = cleanupCompleted;
    }

    protected override async ValueTask PreStartAsync(
        CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
    }

    protected override ValueTask PostStopAsync()
    {
        _cleanupCompleted.TrySetResult();
        return ValueTask.CompletedTask;
    }
}
