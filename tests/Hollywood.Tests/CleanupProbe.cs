#nullable enable

namespace Hollywood.Tests;

internal sealed class CleanupProbe
{
    public TaskCompletionSource Completed { get; } = NewSource();
    public TaskCompletionSource Release { get; } = NewSource();
    public TaskCompletionSource Started { get; } = NewSource();

    private static TaskCompletionSource NewSource() => new(
        TaskCreationOptions.RunContinuationsAsynchronously);
}
