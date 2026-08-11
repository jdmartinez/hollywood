#nullable enable

namespace Hollywood.Tests;

internal sealed class FailureProbe
{
    private readonly int _expectedCount;

    public FailureProbe(int expectedCount)
    {
        _expectedCount = expectedCount;
    }

    public List<ActorFailure> Values { get; } = [];
    public TaskCompletionSource Reported { get; } = new(
        TaskCreationOptions.RunContinuationsAsynchronously);

    public void Report(ActorFailure failure)
    {
        Values.Add(failure);
        if (Values.Count == _expectedCount)
        {
            Reported.TrySetResult();
        }
    }
}
