#nullable enable

namespace Hollywood.Tests;

public sealed class ActorSystemStoppingTests
{
    private static readonly TimeSpan _testTimeout = TimeSpan.FromSeconds(5);

    [Fact(DisplayName = "Should_ContinueCleanupAfterStopWaitCancellation_When_StopIsCancelled")]
    public async Task Should_ContinueCleanupAfterStopWaitCancellation_When_StopIsCancelled()
    {
        await using var system = ActorSystem.Create();
        var probe = new CleanupProbe();
        var reference = await system.SpawnAsync(
            "cancel-stop",
            () => new ControlledCleanupActor(probe));
        using var cancellation = new CancellationTokenSource();

        var stop = system.StopAsync(reference, cancellation.Token);
        await probe.Started.Task.WaitAsync(_testTimeout);
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stop);
        Assert.False(probe.Completed.Task.IsCompleted);

        probe.Release.TrySetResult();
        await probe.Completed.Task.WaitAsync(_testTimeout);
        await system.StopAsync(reference);
        var replacement = await system.SpawnAsync(
            "cancel-stop",
            () => new EmptyActor());
        Assert.Equal("cancel-stop", replacement.Name);
    }

    [Fact(DisplayName = "Should_FinishSelectedMessageAndDiscardLaterMessages_When_ExternallyStopped")]
    public async Task Should_FinishSelectedMessageAndDiscardLaterMessages_When_ExternallyStopped()
    {
        await using var system = ActorSystem.Create();
        var probe = new OrderedProbe();
        var reference = await system.SpawnAsync(
            "selected-message",
            () => new OrderedActor(probe));

        reference.Tell(1);
        await probe.FirstStarted.Task.WaitAsync(_testTimeout);
        reference.Tell(2);
        reference.Tell(3);

        var stop = system.StopAsync(reference);
        probe.FirstRelease.TrySetResult();
        await stop.WaitAsync(_testTimeout);
        reference.Tell(4);

        Assert.Equal([1], probe.Values);
    }

    [Fact(DisplayName = "Should_CompleteRepeatedStopsAndDisposals_When_CleanupIsIdempotent")]
    public async Task Should_CompleteRepeatedStopsAndDisposals_When_CleanupIsIdempotent()
    {
        var system = ActorSystem.Create();
        var reference = await system.SpawnAsync("idempotent", () => new EmptyActor());

        await Task.WhenAll(
            system.StopAsync(reference),
            system.StopAsync(reference));
        await system.StopAsync(reference);
        await system.StopAsync(ActorRefs.Nobody);
        await system.DisposeAsync();
        await system.DisposeAsync();
    }

    [Fact(DisplayName = "Should_ReleaseNameAfterCleanupFailure_When_ActorStops")]
    public async Task Should_ReleaseNameAfterCleanupFailure_When_ActorStops()
    {
        await using var system = ActorSystem.Create();
        var probe = new CleanupProbe();
        var reference = await system.SpawnAsync(
            "cleanup-failure",
            () => new ControlledCleanupActor(
                probe,
                new InvalidOperationException("cleanup failure")));

        var stop = system.StopAsync(reference);
        await probe.Started.Task.WaitAsync(_testTimeout);
        probe.Release.TrySetResult();
        await stop.WaitAsync(_testTimeout);

        var replacement = await system.SpawnAsync(
            "cleanup-failure",
            () => new EmptyActor());
        Assert.Equal("cleanup-failure", replacement.Name);
    }

    [Fact(DisplayName = "Should_StopActorsInParallel_When_SystemIsDisposed")]
    public async Task Should_StopActorsInParallel_When_SystemIsDisposed()
    {
        await using var system = ActorSystem.Create();
        var firstProbe = new CleanupProbe();
        var secondProbe = new CleanupProbe();
        await system.SpawnAsync(
            "first-cleanup",
            () => new ControlledCleanupActor(firstProbe));
        await system.SpawnAsync(
            "second-cleanup",
            () => new ControlledCleanupActor(secondProbe));

        var dispose = system.DisposeAsync().AsTask();
        await Task.WhenAll(
            firstProbe.Started.Task.WaitAsync(_testTimeout),
            secondProbe.Started.Task.WaitAsync(_testTimeout));

        firstProbe.Release.TrySetResult();
        secondProbe.Release.TrySetResult();
        await dispose.WaitAsync(_testTimeout);
    }
}
