#nullable enable

namespace Hollywood.Tests;

internal sealed class FailingStartupActor : Actor
{
    private readonly TaskCompletionSource _cleanupCompleted;
    private readonly Exception _failure;

    public FailingStartupActor(
        TaskCompletionSource cleanupCompleted,
        Exception failure)
    {
        _cleanupCompleted = cleanupCompleted;
        _failure = failure;
        Self.Tell("discarded");
    }

    protected override ValueTask PreStartAsync(CancellationToken cancellationToken)
    {
        throw _failure;
    }

    protected override ValueTask PostStopAsync()
    {
        _cleanupCompleted.TrySetResult();
        return ValueTask.CompletedTask;
    }
}
