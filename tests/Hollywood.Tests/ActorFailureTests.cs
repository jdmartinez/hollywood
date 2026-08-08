#nullable enable

using System.Diagnostics;

namespace Hollywood.Tests;

public sealed class ActorFailureTests
{
    private static readonly TimeSpan _testTimeout = TimeSpan.FromSeconds(5);

    [Fact(DisplayName = "Should_ContainOuterLoopFailureAndReleaseName_When_WaitFails")]
    public async Task Should_ContainOuterLoopFailureAndReleaseName_When_WaitFails()
    {
        var loopFailure = new InvalidOperationException("outer loop failure");
        var failures = new FailureProbe(1);
        var waitStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseWait = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var received = new TaskCompletionSource<string>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var system = new ActorSystem(
            (name, factory, stopped) => new FailingOuterLoopCell(
                name,
                factory,
                stopped,
                waitStarted,
                releaseWait,
                loopFailure,
                failures.Report));

        try
        {
            var reference = await system.SpawnAsync(
                "outer-loop",
                () => new RecordingActor(received));
            await waitStarted.Task.WaitAsync(_testTimeout);
            reference.Tell("pending");
            releaseWait.TrySetResult();

            await failures.Reported.Task.WaitAsync(_testTimeout);
            await system.StopAsync(reference);

            Assert.Single(failures.Values);
            Assert.Same(loopFailure, failures.Values[0].Exception);
            Assert.Null(failures.Values[0].MessageType);
            Assert.False(received.Task.IsCompleted);

            var replacement = await system.SpawnAsync(
                "outer-loop",
                () => new EmptyActor());
            Assert.Equal("outer-loop", replacement.Name);
        }
        finally
        {
            await system.DisposeAsync();
        }
    }

    [Fact(DisplayName = "Should_CancelReplacementStartup_When_StopWinsDuringRestart")]
    public async Task Should_CancelReplacementStartup_When_StopWinsDuringRestart()
    {
        var probe = new RestartProbe(new InvalidOperationException("message failure"));
        var restartStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var restartBlock = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var failures = new List<ActorFailure>();

        await using var system = CreateSystem(failures.Add);
        var reference = await system.SpawnAsync(
            "stop-restart",
            () => new RestartActor(
                probe,
                startup: async (instance, cancellationToken) =>
                {
                    if (instance == 2)
                    {
                        restartStarted.TrySetResult();
                        await restartBlock.Task.WaitAsync(cancellationToken);
                    }
                }));

        reference.Tell(1);
        await restartStarted.Task.WaitAsync(_testTimeout);
        await system.StopAsync(reference).WaitAsync(_testTimeout);

        Assert.Single(failures);
        Assert.Equal(
            ["constructed:1", "cleaned:1", "constructed:2", "cleaned:2"],
            probe.Events);

        var replacement = await system.SpawnAsync(
            "stop-restart",
            () => new EmptyActor());
        Assert.Equal("stop-restart", replacement.Name);
    }

    [Fact(DisplayName = "Should_ReportThroughTraceFallback_When_NoFailureHandlerExists")]
    public async Task Should_ReportThroughTraceFallback_When_NoFailureHandlerExists()
    {
        var listener = new FailureTraceListener();
        Trace.Listeners.Add(listener);

        try
        {
            var probe = new RestartProbe(new InvalidOperationException("message failure"));
            await using var system = ActorSystem.Create();
            var reference = await system.SpawnAsync(
                "trace-fallback",
                () => new RestartActor(probe));

            reference.Tell(1);
            reference.Tell(2);
            await probe.Handled.Task.WaitAsync(_testTimeout);

            Assert.Contains(
                listener.Messages,
                message => message.Contains("trace-fallback", StringComparison.Ordinal));
        }
        finally
        {
            Trace.Listeners.Remove(listener);
        }
    }

    [Fact(DisplayName = "Should_KeepIdentityAndPendingFifo_When_SynchronousHandlerFails")]
    public async Task Should_KeepIdentityAndPendingFifo_When_SynchronousHandlerFails()
    {
        var failure = new InvalidOperationException("message failure");
        var probe = new RestartProbe(failure, expectedHandledCount: 3);
        var failures = new List<ActorFailure>();

        await using var system = CreateSystem(failures.Add);
        var reference = await system.SpawnAsync(
            "restart",
            () => new RestartActor(probe));

        reference.Tell(1);
        reference.Tell(2);
        reference.Tell(3);
        reference.Tell(4);
        await probe.Handled.Task.WaitAsync(_testTimeout);

        Assert.Equal(2, probe.InstanceCount);
        Assert.Equal(["constructed:1", "cleaned:1", "constructed:2"], probe.Events);
        Assert.Equal([2, 3, 4], probe.HandledValues);
        Assert.Equal([1, 2, 3], probe.MutableStateValues);
        Assert.All(probe.References, actorReference => Assert.Same(reference, actorReference));
        Assert.Single(failures);
        Assert.Equal("restart", failures[0].ActorName);
        Assert.Equal(typeof(RestartActor), failures[0].ActorType);
        Assert.Equal(typeof(int), failures[0].MessageType);
        Assert.Same(failure, failures[0].Exception);
    }

    [Theory(DisplayName = "Should_RestartAfterAnyHandlerException_When_HandlerFailureIsRaised")]
    [InlineData(FailureMode.Synchronous)]
    [InlineData(FailureMode.Asynchronous)]
    [InlineData(FailureMode.SynchronousCancellation)]
    [InlineData(FailureMode.AsynchronousCancellation)]
    public async Task Should_RestartAfterAnyHandlerException_When_HandlerFailureIsRaised(
        FailureMode mode)
    {
        Exception failure = mode is FailureMode.SynchronousCancellation
            or FailureMode.AsynchronousCancellation
            ? new OperationCanceledException("handler cancelled")
            : new InvalidOperationException("handler failure");
        var probe = new RestartProbe(failure);
        var failures = new List<ActorFailure>();

        await using var system = CreateSystem(failures.Add);
        var reference = await system.SpawnAsync(
            $"handler-{mode}",
            () => new HandlerFailureActor(probe, mode));

        reference.Tell(1);
        reference.Tell(2);
        await probe.Handled.Task.WaitAsync(_testTimeout);

        Assert.Single(failures);
        Assert.Same(failure, failures[0].Exception);
        Assert.Equal(typeof(int), failures[0].MessageType);
        Assert.Equal([2], probe.HandledValues);
    }

    [Fact(DisplayName = "Should_StopPermanentlyAndReleaseName_When_ReplacementConstructionFails")]
    public async Task Should_StopPermanentlyAndReleaseName_When_ReplacementConstructionFails()
    {
        var messageFailure = new InvalidOperationException("message failure");
        var replacementFailure = new InvalidOperationException("replacement failure");
        var failures = new FailureProbe(2);
        var probe = new RestartProbe(messageFailure);
        var factoryCalls = 0;

        await using var system = CreateSystem(failures.Report);
        var reference = await system.SpawnAsync(
            "replacement-failure",
            () => Interlocked.Increment(ref factoryCalls) == 1
                ? new RestartActor(probe)
                : throw replacementFailure);

        reference.Tell(1);
        reference.Tell(2);
        await failures.Reported.Task.WaitAsync(_testTimeout);
        await system.StopAsync(reference);

        Assert.Equal(2, failures.Values.Count);
        Assert.Equal(typeof(int), failures.Values[0].MessageType);
        Assert.Null(failures.Values[1].MessageType);
        Assert.Same(messageFailure, failures.Values[0].Exception);
        Assert.Same(replacementFailure, failures.Values[1].Exception);

        var replacement = await system.SpawnAsync(
            "replacement-failure",
            () => new EmptyActor());
        replacement.Tell("ignored");
    }

    [Fact(DisplayName = "Should_ContinueReplacement_When_FailedActorCleanupThrows")]
    public async Task Should_ContinueReplacement_When_FailedActorCleanupThrows()
    {
        var messageFailure = new InvalidOperationException("message failure");
        var cleanupFailure = new InvalidOperationException("cleanup failure");
        var probe = new RestartProbe(messageFailure);
        var failures = new List<ActorFailure>();

        await using var system = CreateSystem(failures.Add);
        var reference = await system.SpawnAsync(
            "cleanup-restart",
            () => new RestartActor(
                probe,
                cleanup: instance => instance == 1
                    ? ValueTask.FromException(cleanupFailure)
                    : ValueTask.CompletedTask));

        reference.Tell(1);
        reference.Tell(2);
        await probe.Handled.Task.WaitAsync(_testTimeout);

        Assert.Equal(2, failures.Count);
        Assert.Same(messageFailure, failures[0].Exception);
        Assert.Same(cleanupFailure, failures[1].Exception);
        Assert.Equal([2], probe.HandledValues);
    }

    [Fact(DisplayName = "Should_ContinueRuntime_When_FailureCallbackThrows")]
    public async Task Should_ContinueRuntime_When_FailureCallbackThrows()
    {
        var probe = new RestartProbe(new InvalidOperationException("message failure"));

        await using var system = CreateSystem(
            _ => throw new Exception("callback failure"));
        var reference = await system.SpawnAsync(
            "callback-failure",
            () => new RestartActor(probe));

        reference.Tell(1);
        reference.Tell(2);
        await probe.Handled.Task.WaitAsync(_testTimeout);

        Assert.Equal([2], probe.HandledValues);
    }

    [Fact(DisplayName = "Should_StopPermanently_When_ReplacementReadinessFails")]
    public async Task Should_StopPermanently_When_ReplacementReadinessFails()
    {
        var messageFailure = new InvalidOperationException("message failure");
        var startupFailure = new InvalidOperationException("replacement startup failure");
        var probe = new RestartProbe(messageFailure);
        var failures = new FailureProbe(2);

        await using var system = CreateSystem(failures.Report);
        var reference = await system.SpawnAsync(
            "readiness-failure",
            () => new RestartActor(
                probe,
                startup: (instance, _) => instance == 2
                    ? ValueTask.FromException(startupFailure)
                    : ValueTask.CompletedTask));

        reference.Tell(1);
        reference.Tell(2);
        await failures.Reported.Task.WaitAsync(_testTimeout);
        await system.StopAsync(reference);

        Assert.Equal(2, failures.Values.Count);
        Assert.Same(messageFailure, failures.Values[0].Exception);
        Assert.Same(startupFailure, failures.Values[1].Exception);
        Assert.Equal(
            ["constructed:1", "cleaned:1", "constructed:2", "cleaned:2"],
            probe.Events);

        var replacement = await system.SpawnAsync(
            "readiness-failure",
            () => new EmptyActor());
        Assert.Equal("readiness-failure", replacement.Name);
    }

    [Fact(DisplayName = "Should_StopPermanently_When_ReplacementReusesActorInstance")]
    public async Task Should_StopPermanently_When_ReplacementReusesActorInstance()
    {
        var messageFailure = new InvalidOperationException("message failure");
        var probe = new RestartProbe(messageFailure);
        var failures = new FailureProbe(2);
        RestartActor? first = null;

        await using var system = CreateSystem(failures.Report);
        var reference = await system.SpawnAsync(
            "reused-instance",
            () => first ??= new RestartActor(probe));

        reference.Tell(1);
        await failures.Reported.Task.WaitAsync(_testTimeout);
        await system.StopAsync(reference);

        Assert.Equal(2, failures.Values.Count);
        Assert.IsType<InvalidOperationException>(failures.Values[1].Exception);
        Assert.Null(failures.Values[1].MessageType);

        var replacement = await system.SpawnAsync(
            "reused-instance",
            () => new EmptyActor());
        Assert.NotSame(reference, replacement);
    }

    [Fact(DisplayName = "Should_AllowRepeatedRestarts_When_EachReplacementReadies")]
    public async Task Should_AllowRepeatedRestarts_When_EachReplacementReadies()
    {
        var failure = new InvalidOperationException("repeat failure");
        var probe = new RestartProbe(failure, failedInstanceCount: 3);
        var failures = new List<ActorFailure>();

        await using var system = CreateSystem(failures.Add);
        var reference = await system.SpawnAsync(
            "repeated-restart",
            () => new RestartActor(probe));

        reference.Tell(1);
        reference.Tell(2);
        reference.Tell(3);
        reference.Tell(4);
        await probe.Handled.Task.WaitAsync(_testTimeout);

        Assert.Equal(4, probe.InstanceCount);
        Assert.Equal(3, failures.Count);
        Assert.Equal([4], probe.HandledValues);
    }

    private static ActorSystem CreateSystem(Action<ActorFailure> failureHandler) =>
        ActorSystem.Create(configuration =>
            configuration.WithFailureHandler(failureHandler));
}
