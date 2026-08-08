#nullable enable

namespace Hollywood.Tests;

internal sealed class RestartProbe
{
    private readonly int _expectedHandledCount;
    private int _instanceCount;

    public RestartProbe(
        Exception failure,
        int failedInstanceCount = 1,
        int expectedHandledCount = 1)
    {
        Failure = failure;
        FailedInstanceCount = failedInstanceCount;
        _expectedHandledCount = expectedHandledCount;
    }

    public Exception Failure { get; }
    public int FailedInstanceCount { get; }
    public List<string> Events { get; } = [];
    public List<int> HandledValues { get; } = [];
    public List<int> MutableStateValues { get; } = [];
    public List<IActorRef> References { get; } = [];
    public TaskCompletionSource Handled { get; } = new(
        TaskCreationOptions.RunContinuationsAsynchronously);
    public int InstanceCount => Volatile.Read(ref _instanceCount);

    public int Constructed()
    {
        var instance = Interlocked.Increment(ref _instanceCount);
        Events.Add($"constructed:{instance}");
        return instance;
    }

    public void Cleaned(int instance) => Events.Add($"cleaned:{instance}");

    public void Record(int value, int mutableState, IActorRef reference)
    {
        HandledValues.Add(value);
        MutableStateValues.Add(mutableState);
        References.Add(reference);
        if (HandledValues.Count == _expectedHandledCount)
        {
            Handled.TrySetResult();
        }
    }
}
