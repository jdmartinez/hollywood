#nullable enable

namespace Hollywood.Tests;

internal sealed class SelfStoppingActor : Actor
{
    private readonly StopProbe _probe;

    public SelfStoppingActor(StopProbe probe)
    {
        _probe = probe;
        Receive<int>(message =>
        {
            if (message == 1)
            {
                _probe.FirstMessage.TrySetResult();
                Stop();
            }
            else
            {
                _probe.SecondMessage.TrySetResult();
            }
        });
    }

    protected override ValueTask PostStopAsync()
    {
        _probe.Cleanup.TrySetResult();
        return ValueTask.CompletedTask;
    }
}
