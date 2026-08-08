#nullable enable

namespace Hollywood.Tests;

internal sealed class RestartActor : Actor
{
    private readonly Func<int, CancellationToken, ValueTask>? _startup;
    private readonly Func<int, ValueTask>? _cleanup;
    private readonly RestartProbe _probe;
    private readonly int _instance;
    private int _mutableState;

    public RestartActor(
        RestartProbe probe,
        Func<int, CancellationToken, ValueTask>? startup = null,
        Func<int, ValueTask>? cleanup = null)
    {
        _probe = probe;
        _startup = startup;
        _cleanup = cleanup;
        _instance = probe.Constructed();
        Receive<int>(Handle);
    }

    protected override ValueTask PreStartAsync(CancellationToken cancellationToken) =>
        _startup?.Invoke(_instance, cancellationToken) ?? ValueTask.CompletedTask;

    protected override ValueTask PostStopAsync()
    {
        _probe.Cleaned(_instance);
        return _cleanup?.Invoke(_instance) ?? ValueTask.CompletedTask;
    }

    private void Handle(int value)
    {
        _mutableState++;
        if (_instance <= _probe.FailedInstanceCount)
        {
            throw _probe.Failure;
        }

        _probe.Record(value, _mutableState, Self);
    }
}
