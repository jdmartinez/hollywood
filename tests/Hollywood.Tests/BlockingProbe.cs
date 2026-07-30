#nullable enable

namespace Hollywood.Tests;

internal sealed class BlockingProbe
{
    public TaskCompletionSource Completed { get; } = new(
        TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(
        TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Started { get; } = new(
        TaskCreationOptions.RunContinuationsAsynchronously);
}
