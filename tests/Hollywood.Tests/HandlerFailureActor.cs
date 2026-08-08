#nullable enable

namespace Hollywood.Tests;

internal sealed class HandlerFailureActor : Actor
{
    private readonly RestartProbe _probe;
    private readonly int _instance;
    private int _mutableState;

    public HandlerFailureActor(RestartProbe probe, FailureMode mode)
    {
        _probe = probe;
        _instance = probe.Constructed();
        if (mode is FailureMode.Synchronous or FailureMode.SynchronousCancellation)
        {
            Receive<int>(HandleSync);
        }
        else
        {
            ReceiveAsync<int>(HandleAsync);
        }
    }

    private void HandleSync(int value)
    {
        if (_instance == 1)
        {
            throw _probe.Failure;
        }

        Record(value);
    }

    private async ValueTask HandleAsync(int value)
    {
        await Task.Yield();
        if (_instance == 1)
        {
            throw _probe.Failure;
        }

        Record(value);
    }

    private void Record(int value)
    {
        _mutableState++;
        _probe.Record(value, _mutableState, Self);
    }
}
