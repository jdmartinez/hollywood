#nullable enable

using System.Collections.Concurrent;

namespace Hollywood.Tests;

public sealed class DirectActorPathTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(5);

    [Fact(DisplayName = "Should_ProcessMessage_When_ActorIsSpawned")]
    public async Task Should_ProcessMessage_When_ActorIsSpawned()
    {
        await using var system = ActorSystem.Create();
        var actor = new RecordingActor();
        var reference = await system.SpawnAsync("recorder", () => actor);

        reference.Tell("hello");

        Assert.Equal("recorder", reference.Name);
        Assert.Equal("hello", await actor.Received.WaitAsync(TestTimeout));
    }

    [Fact(DisplayName = "Should_ReturnFromTell_When_ActorWorkIsBlocked")]
    public async Task Should_ReturnFromTell_When_ActorWorkIsBlocked()
    {
        await using var system = ActorSystem.Create();
        var actor = new BlockingActor();
        var reference = await system.SpawnAsync("blocking", () => actor);
        var tell = Task.Run(() => reference.Tell("work"));

        try
        {
            await actor.Started.WaitAsync(TestTimeout);
            await tell.WaitAsync(TestTimeout);
            Assert.False(actor.Completed.IsCompleted);
        }
        finally
        {
            actor.Release();
        }

        await actor.Completed.WaitAsync(TestTimeout);
    }

    [Fact(DisplayName = "Should_ProcessMessagesSeriallyInFifoOrder_When_WorkIsAsynchronous")]
    public async Task Should_ProcessMessagesSeriallyInFifoOrder_When_WorkIsAsynchronous()
    {
        await using var system = ActorSystem.Create();
        var actor = new OrderedActor();
        var reference = await system.SpawnAsync("ordered", () => actor);

        reference.Tell(1);
        await actor.FirstStarted.WaitAsync(TestTimeout);
        reference.Tell(2);
        reference.Tell(3);

        try
        {
            Assert.Equal([1], actor.Values);
        }
        finally
        {
            actor.ReleaseFirst();
        }

        await actor.Completed.WaitAsync(TestTimeout);
        Assert.Equal([1, 2, 3], actor.Values);
        Assert.False(actor.HandlersOverlapped);
    }

    private sealed class RecordingActor : Actor
    {
        private readonly TaskCompletionSource<string> _received = new(
            TaskCreationOptions.RunContinuationsAsynchronously);

        public RecordingActor()
        {
            Receive<string>(message => _received.TrySetResult(message));
        }

        public Task<string> Received => _received.Task;
    }

    private sealed class BlockingActor : Actor
    {
        private readonly TaskCompletionSource _completed = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _started = new(
            TaskCreationOptions.RunContinuationsAsynchronously);

        public BlockingActor()
        {
            ReceiveAsync<string>(async _ =>
            {
                _started.TrySetResult();
                await _release.Task;
                _completed.TrySetResult();
            });
        }

        public Task Completed => _completed.Task;
        public Task Started => _started.Task;

        public void Release() => _release.TrySetResult();
    }

    private sealed class OrderedActor : Actor
    {
        private readonly ConcurrentQueue<int> _values = new();
        private readonly TaskCompletionSource _completed = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _firstRelease = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _firstStarted = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private int _activeHandlers;
        private int _handledMessages;
        private int _handlersOverlapped;

        public OrderedActor()
        {
            ReceiveAsync<int>(async value =>
            {
                if (Interlocked.Increment(ref _activeHandlers) > 1)
                {
                    Interlocked.Exchange(ref _handlersOverlapped, 1);
                }

                try
                {
                    _values.Enqueue(value);
                    if (value == 1)
                    {
                        _firstStarted.TrySetResult();
                        await _firstRelease.Task;
                    }
                }
                finally
                {
                    Interlocked.Decrement(ref _activeHandlers);
                    if (Interlocked.Increment(ref _handledMessages) == 3)
                    {
                        _completed.TrySetResult();
                    }
                }
            });
        }

        public Task Completed => _completed.Task;
        public Task FirstStarted => _firstStarted.Task;
        public bool HandlersOverlapped => Volatile.Read(ref _handlersOverlapped) != 0;
        public int[] Values => _values.ToArray();

        public void ReleaseFirst() => _firstRelease.TrySetResult();
    }
}
