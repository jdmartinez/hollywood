#nullable enable

namespace Hollywood.Tests;

public sealed class InvocationContextTests
{
    private static readonly TimeSpan _testTimeout = TimeSpan.FromSeconds(5);

    [Fact(DisplayName = "Should_ExposeStableSelfAndEnvelopeSender_When_MessageRuns")]
    public async Task Should_ExposeStableSelfAndEnvelopeSender_When_MessageRuns()
    {
        await using var system = ActorSystem.Create();
        var targetProbe = new SenderProbe();
        var target = await system.SpawnAsync(
            "target",
            () => new SenderActor(targetProbe));
        var contextProbe = new ContextProbe();
        var context = await system.SpawnAsync(
            "context",
            () => new ContextActor(target, contextProbe));
        var explicitSender = await system.SpawnAsync(
            "explicit-sender",
            () => new EmptyActor());

        context.Tell("run", explicitSender);

        await contextProbe.Completed.Task.WaitAsync(_testTimeout);
        await targetProbe.ImplicitSender.Task.WaitAsync(_testTimeout);

        Assert.Same(contextProbe.ConstructorSelf, contextProbe.StartupSelf);
        Assert.Same(contextProbe.ConstructorSelf, contextProbe.MessageSelf);
        Assert.Same(explicitSender, contextProbe.MessageSender);
        Assert.Same(contextProbe.ConstructorSelf, targetProbe.ImplicitSenderValue);
        Assert.Same(ActorRefs.Nobody, targetProbe.ConstructorSender);
        Assert.Same(ActorRefs.Nobody, targetProbe.StartupSender);

        target.Tell("outside");
        await targetProbe.OutsideSender.Task.WaitAsync(_testTimeout);
        Assert.Same(ActorRefs.Nobody, targetProbe.OutsideSenderValue);

        await system.StopAsync(target);
        Assert.Same(ActorRefs.Nobody, targetProbe.CleanupSender);
    }

    [Fact(DisplayName = "Should_InvalidateDetachedInvocation_When_MessageCompletes")]
    public async Task Should_InvalidateDetachedInvocation_When_MessageCompletes()
    {
        await using var system = ActorSystem.Create();
        var targetProbe = new SenderProbe();
        var target = await system.SpawnAsync(
            "detached-target",
            () => new SenderActor(targetProbe));
        var contextProbe = new ContextProbe();
        var context = await system.SpawnAsync(
            "detached-context",
            () => new ContextActor(target, contextProbe));

        context.Tell("detach");
        await contextProbe.Completed.Task.WaitAsync(_testTimeout);
        contextProbe.ReleaseDetached.TrySetResult();

        await targetProbe.DetachedSender.Task.WaitAsync(_testTimeout);
        await contextProbe.DetachedActivity.Task.WaitAsync(_testTimeout);
        await contextProbe.DetachedBecomeFailure.Task.WaitAsync(_testTimeout);
        await contextProbe.DetachedStopFailure.Task.WaitAsync(_testTimeout);

        Assert.Same(ActorRefs.Nobody, targetProbe.DetachedSenderValue);
        Assert.Null(contextProbe.DetachedActivityValue);
        Assert.IsType<InvalidOperationException>(contextProbe.DetachedBecomeFailureValue);
        Assert.IsType<InvalidOperationException>(contextProbe.DetachedStopFailureValue);
    }

    [Fact(DisplayName = "Should_StopAfterCurrentMessage_When_ActorRequestsStop")]
    public async Task Should_StopAfterCurrentMessage_When_ActorRequestsStop()
    {
        await using var system = ActorSystem.Create();
        var probe = new StopProbe();
        var reference = await system.SpawnAsync(
            "self-stopping",
            () => new SelfStoppingActor(probe));

        reference.Tell(1);
        await probe.FirstMessage.Task.WaitAsync(_testTimeout);
        reference.Tell(2);
        await probe.Cleanup.Task.WaitAsync(_testTimeout);

        Assert.False(probe.SecondMessage.Task.IsCompleted);
    }

    [Fact(DisplayName = "Should_RejectNullMessageAndSender_When_QueueingExplicitSend")]
    public async Task Should_RejectNullMessageAndSender_When_QueueingExplicitSend()
    {
        await using var system = ActorSystem.Create();
        var reference = await system.SpawnAsync("validation", () => new EmptyActor());
        var sender = await system.SpawnAsync("sender", () => new EmptyActor());

        Assert.Throws<ArgumentNullException>(() => reference.Tell(null!, sender));
        Assert.Throws<ArgumentNullException>(() => reference.Tell("message", null!));
    }
}
