#nullable enable

namespace Hollywood.Tests;

internal sealed class FailingOuterLoopCell : ActorCell
{
    private readonly TaskCompletionSource _waitStarted;
    private readonly TaskCompletionSource _releaseWait;
    private readonly Exception _failure;

    public FailingOuterLoopCell(
        string name,
        Func<Actor> actorFactory,
        Action<ActorCell> stoppedCallback,
        TaskCompletionSource waitStarted,
        TaskCompletionSource releaseWait,
        Exception failure,
        Action<ActorFailure> failureHandler)
        : base(name, actorFactory, stoppedCallback, failureHandler)
    {
        _waitStarted = waitStarted;
        _releaseWait = releaseWait;
        _failure = failure;
    }

    protected override async ValueTask<bool> WaitToReadAsync()
    {
        _waitStarted.TrySetResult();
        await _releaseWait.Task;
        throw _failure;
    }
}
