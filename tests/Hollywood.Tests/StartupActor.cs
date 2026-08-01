#nullable enable

namespace Hollywood.Tests;

internal sealed class StartupActor : Actor
{
    private readonly TaskCompletionSource _preStartStarted;
    private readonly TaskCompletionSource _releasePreStart;

    public StartupActor(
        TaskCompletionSource preStartStarted,
        TaskCompletionSource releasePreStart,
        TaskCompletionSource received)
    {
        Receive<string>(_ => received.TrySetResult());
        Self.Tell("startup");
        _preStartStarted = preStartStarted;
        _releasePreStart = releasePreStart;
    }

    protected override async ValueTask PreStartAsync(
        CancellationToken cancellationToken)
    {
        _preStartStarted.TrySetResult();
        await _releasePreStart.Task.WaitAsync(cancellationToken);
    }
}
