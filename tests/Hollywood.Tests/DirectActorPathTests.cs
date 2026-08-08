#nullable enable

namespace Hollywood.Tests;

public sealed class DirectActorPathTests
{
    private static readonly TimeSpan _testTimeout = TimeSpan.FromSeconds(5);

    [Fact(DisplayName = "Should_KeepCreateContracts_When_ConfigurationOverloadExists")]
    public void Should_KeepCreateContracts_When_ConfigurationOverloadExists()
    {
        var parameterless = typeof(ActorSystem).GetMethod(
            nameof(ActorSystem.Create),
            Type.EmptyTypes);
        var configured = typeof(ActorSystem).GetMethod(
            nameof(ActorSystem.Create),
            [typeof(Action<HollywoodConfigurationBuilder>)]);

        Assert.NotNull(parameterless);
        Assert.NotNull(configured);
    }

    [Fact(DisplayName = "Should_ProcessMessage_When_ActorIsSpawned")]
    public async Task Should_ProcessMessage_When_ActorIsSpawned()
    {
        await using var system = ActorSystem.Create();
        var received = new TaskCompletionSource<string>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var reference = await system.SpawnAsync(
            "recorder",
            () => new RecordingActor(received));

        reference.Tell("hello");

        Assert.Equal("recorder", reference.Name);
        Assert.Equal("hello", await received.Task.WaitAsync(_testTimeout));
    }

    [Fact(DisplayName = "Should_ReturnFromTell_When_ActorWorkIsBlocked")]
    public async Task Should_ReturnFromTell_When_ActorWorkIsBlocked()
    {
        await using var system = ActorSystem.Create();
        var probe = new BlockingProbe();
        var reference = await system.SpawnAsync(
            "blocking",
            () => new BlockingActor(probe));
        var tell = Task.Run(() => reference.Tell("work"));

        try
        {
            await probe.Started.Task.WaitAsync(_testTimeout);
            await tell.WaitAsync(_testTimeout);
            Assert.False(probe.Completed.Task.IsCompleted);
        }
        finally
        {
            probe.Release.TrySetResult();
        }

        await probe.Completed.Task.WaitAsync(_testTimeout);
    }

    [Fact(DisplayName = "Should_ProcessMessagesSeriallyInFifoOrder_When_WorkIsAsynchronous")]
    public async Task Should_ProcessMessagesSeriallyInFifoOrder_When_WorkIsAsynchronous()
    {
        await using var system = ActorSystem.Create();
        var probe = new OrderedProbe();
        var reference = await system.SpawnAsync(
            "ordered",
            () => new OrderedActor(probe));

        reference.Tell(1);
        await probe.FirstStarted.Task.WaitAsync(_testTimeout);
        reference.Tell(2);
        reference.Tell(3);

        try
        {
            Assert.Equal([1], probe.Values);
        }
        finally
        {
            probe.FirstRelease.TrySetResult();
        }

        await probe.Completed.Task.WaitAsync(_testTimeout);
        Assert.Equal([1, 2, 3], probe.Values);
        Assert.False(probe.HandlersOverlapped);
    }
}
