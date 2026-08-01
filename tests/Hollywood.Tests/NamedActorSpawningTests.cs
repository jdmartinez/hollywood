namespace Hollywood.Tests;

public sealed class NamedActorSpawningTests
{
    private static readonly TimeSpan _testTimeout = TimeSpan.FromSeconds(5);

    [Theory(DisplayName = "Should_RejectInvalidNameBeforeFactory_When_NameIsInvalid")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    [InlineData(" actor")]
    [InlineData("actor ")]
    [InlineData("$nobody")]
    public async Task Should_RejectInvalidNameBeforeFactory_When_NameIsInvalid(
        string? name)
    {
        await using var system = ActorSystem.Create();
        var factoryCalled = false;

        await Assert.ThrowsAnyAsync<ArgumentException>(() => system.SpawnAsync(
            name!,
            () =>
            {
                factoryCalled = true;
                return new EmptyActor();
            }));

        Assert.False(factoryCalled);
    }

    [Fact(DisplayName = "Should_ReserveExactNamesBeforeFactory_When_SpawnsOverlap")]
    public async Task Should_ReserveExactNamesBeforeFactory_When_SpawnsOverlap()
    {
        await using var system = ActorSystem.Create();
        var factoryStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFactory = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var duplicateFactoryCalled = false;

        var firstSpawn = system.SpawnAsync(
            "Counter",
            () =>
            {
                factoryStarted.TrySetResult();
                releaseFactory.Task.GetAwaiter().GetResult();
                return new EmptyActor();
            });

        await factoryStarted.Task.WaitAsync(_testTimeout);
        var duplicate = Task.Run(() => system.SpawnAsync(
            "Counter",
            () =>
            {
                duplicateFactoryCalled = true;
                return new EmptyActor();
            }));
        var lowerCase = system.SpawnAsync("counter", () => new EmptyActor());

        await Assert.ThrowsAsync<InvalidOperationException>(() => duplicate);
        var lowerCaseReference = await lowerCase.WaitAsync(_testTimeout);
        releaseFactory.TrySetResult();
        var firstReference = await firstSpawn.WaitAsync(_testTimeout);

        Assert.Equal("Counter", firstReference.Name);
        Assert.Equal("counter", lowerCaseReference.Name);
        Assert.False(duplicateFactoryCalled);
    }

    [Fact(DisplayName = "Should_QueueSelfMessagesUntilReady_When_PreStartIsBlocked")]
    public async Task Should_QueueSelfMessagesUntilReady_When_PreStartIsBlocked()
    {
        await using var system = ActorSystem.Create();
        var preStartStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releasePreStart = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var received = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var spawn = system.SpawnAsync(
            "startup",
            () => new StartupActor(
                preStartStarted,
                releasePreStart,
                received));

        await preStartStarted.Task.WaitAsync(_testTimeout);
        Assert.False(received.Task.IsCompleted);
        releasePreStart.TrySetResult();

        var reference = await spawn.WaitAsync(_testTimeout);
        await received.Task.WaitAsync(_testTimeout);
        Assert.Equal("startup", reference.Name);
    }

    [Fact(DisplayName = "Should_CleanupAndReleaseName_When_StartupFails")]
    public async Task Should_CleanupAndReleaseName_When_StartupFails()
    {
        await using var system = ActorSystem.Create();
        var cleanupCompleted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var startupFailure = new InvalidOperationException("startup failure");

        var failedSpawn = system.SpawnAsync(
            "retry",
            () => new FailingStartupActor(cleanupCompleted, startupFailure));
        var actualFailure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => failedSpawn);

        await cleanupCompleted.Task.WaitAsync(_testTimeout);
        Assert.Same(startupFailure, actualFailure);

        var replacement = await system.SpawnAsync("retry", () => new EmptyActor());
        Assert.Equal("retry", replacement.Name);
    }

    [Fact(DisplayName = "Should_ReturnCancellationAndReleaseName_When_SpawnIsCancelled")]
    public async Task Should_ReturnCancellationAndReleaseName_When_SpawnIsCancelled()
    {
        await using var system = ActorSystem.Create();
        var cleanupCompleted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = new CancellationTokenSource();
        var spawn = system.SpawnAsync(
            "cancelled",
            () => new CancellableStartupActor(cleanupCompleted),
            cancellation.Token);

        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => spawn);
        await cleanupCompleted.Task.WaitAsync(_testTimeout);

        var replacement = await system.SpawnAsync(
            "cancelled",
            () => new EmptyActor());
        Assert.Equal("cancelled", replacement.Name);
    }

    [Fact(DisplayName = "Should_StopOldReference_When_NameIsReused")]
    public async Task Should_StopOldReference_When_NameIsReused()
    {
        await using var system = ActorSystem.Create();
        var oldReceived = new TaskCompletionSource<string>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var newReceived = new TaskCompletionSource<string>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var oldReference = await system.SpawnAsync(
            "reused",
            () => new RecordingActor(oldReceived));
        await system.StopAsync(oldReference);
        var newReference = await system.SpawnAsync(
            "reused",
            () => new RecordingActor(newReceived));

        oldReference.Tell("old");
        newReference.Tell("new");

        await newReceived.Task.WaitAsync(_testTimeout);
        Assert.False(oldReceived.Task.IsCompleted);
        Assert.NotSame(oldReference, newReference);
    }

    private sealed class EmptyActor : Actor
    {
    }

    private sealed class StartupActor : Actor
    {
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

        private readonly TaskCompletionSource _preStartStarted;
        private readonly TaskCompletionSource _releasePreStart;

        protected override async ValueTask PreStartAsync(
            CancellationToken cancellationToken)
        {
            _preStartStarted.TrySetResult();
            await _releasePreStart.Task.WaitAsync(cancellationToken);
        }
    }

    private sealed class FailingStartupActor : Actor
    {
        private readonly TaskCompletionSource _cleanupCompleted;
        private readonly Exception _failure;

        public FailingStartupActor(
            TaskCompletionSource cleanupCompleted,
            Exception failure)
        {
            _cleanupCompleted = cleanupCompleted;
            _failure = failure;
            Self.Tell("discarded");
        }

        protected override ValueTask PreStartAsync(CancellationToken cancellationToken)
        {
            throw _failure;
        }

        protected override ValueTask PostStopAsync()
        {
            _cleanupCompleted.TrySetResult();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class CancellableStartupActor : Actor
    {
        private readonly TaskCompletionSource _cleanupCompleted;

        public CancellableStartupActor(TaskCompletionSource cleanupCompleted)
        {
            _cleanupCompleted = cleanupCompleted;
        }

        protected override async ValueTask PreStartAsync(
            CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }

        protected override ValueTask PostStopAsync()
        {
            _cleanupCompleted.TrySetResult();
            return ValueTask.CompletedTask;
        }
    }
}
