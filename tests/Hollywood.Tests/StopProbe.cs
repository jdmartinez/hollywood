#nullable enable

namespace Hollywood.Tests;

internal sealed class StopProbe
{
    public TaskCompletionSource FirstMessage { get; } = NewSource();
    public TaskCompletionSource SecondMessage { get; } = NewSource();
    public TaskCompletionSource Cleanup { get; } = NewSource();

    private static TaskCompletionSource NewSource() => new(
        TaskCreationOptions.RunContinuationsAsynchronously);
}
