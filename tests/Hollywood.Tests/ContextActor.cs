#nullable enable

using System.Diagnostics;

namespace Hollywood.Tests;

internal sealed class ContextActor : Actor
{
    private readonly IActorRef _target;
    private readonly ContextProbe _probe;

    public ContextActor(IActorRef target, ContextProbe probe)
    {
        _target = target;
        _probe = probe;
        _probe.ConstructorSelf = Self;
        _probe.ConstructorSender = Sender;
        Receive<string>(Handle);
    }

    protected override ValueTask PreStartAsync(CancellationToken cancellationToken)
    {
        _probe.StartupSelf = Self;
        _probe.StartupSender = Sender;
        return ValueTask.CompletedTask;
    }

    private void Handle(string message)
    {
        _probe.MessageSelf = Self;
        _probe.MessageSender = Sender;
        if (message == "run")
        {
            _target.Tell("implicit");
        }

        if (message == "detach")
        {
            using var activity = new Activity("actor-work").Start();
            _ = RunDetachedAsync();
        }

        _probe.Completed.TrySetResult();
    }

    private async Task RunDetachedAsync()
    {
        await _probe.ReleaseDetached.Task;
        _probe.DetachedActivityValue = Activity.Current;
        _probe.DetachedActivity.TrySetResult();
        try
        {
            Become(static () => { });
        }
        catch (Exception exception)
        {
            _probe.DetachedBecomeFailureValue = exception;
            _probe.DetachedBecomeFailure.TrySetResult();
        }

        try
        {
            Stop();
        }
        catch (Exception exception)
        {
            _probe.DetachedStopFailureValue = exception;
            _probe.DetachedStopFailure.TrySetResult();
        }

        _target.Tell("detached");
    }
}
