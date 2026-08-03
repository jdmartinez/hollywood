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
        var failures = new List<ActorFailure>();
        var reported = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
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
                Report));

        try
        {
            var reference = await system.SpawnAsync(
                "outer-loop",
                () => new RecordingActor(received));
            await waitStarted.Task.WaitAsync(_testTimeout);
            reference.Tell("pending");
            releaseWait.TrySetResult();

            await reported.Task.WaitAsync(_testTimeout);
            await system.StopAsync(reference);

            Assert.Single(failures);
            Assert.Same(loopFailure, failures[0].Exception);
            Assert.Null(failures[0].MessageType);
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

        void Report(ActorFailure failure)
        {
            failures.Add(failure);
            reported.TrySetResult();
        }
    }

    [Fact(DisplayName = "Should_CancelReplacementStartup_When_StopWinsDuringRestart")]
    public async Task Should_CancelReplacementStartup_When_StopWinsDuringRestart()
    {
        var probe = new RestartProbe(new InvalidOperationException("message failure"));
        var restartStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var failures = new List<ActorFailure>();

        await using var system = ActorSystem.Create(configuration =>
            configuration.WithFailureHandler(failures.Add));
        var reference = await system.SpawnAsync(
            "stop-restart",
            () => new CancellableReplacementActor(probe, restartStarted));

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

    [Fact(DisplayName = "Should_RestartFreshActorAndReportOriginalFailure_When_SynchronousHandlerThrows")]
    public async Task Should_RestartFreshActorAndReportOriginalFailure_When_SynchronousHandlerThrows()
    {
        var failure = new InvalidOperationException("message failure");
        var probe = new RestartProbe(failure);
        var failures = new List<ActorFailure>();

        await using var system = ActorSystem.Create(configuration =>
            configuration.WithFailureHandler(failures.Add));
        var reference = await system.SpawnAsync(
            "restart",
            () => new RestartActor(probe));

        reference.Tell(1);
        reference.Tell(2);

        await probe.Handled.Task.WaitAsync(_testTimeout);

        Assert.Equal(2, probe.InstanceCount);
        Assert.Equal(["constructed:1", "cleaned:1", "constructed:2"], probe.Events);
        Assert.Equal([2], probe.HandledValues);
        Assert.Single(failures);
        Assert.Equal("restart", failures[0].ActorName);
        Assert.Equal(typeof(RestartActor), failures[0].ActorType);
        Assert.Equal(typeof(int), failures[0].MessageType);
        Assert.Same(failure, failures[0].Exception);

        await system.StopAsync(reference);
    }

    [Theory(DisplayName = "Should_RestartAfterAnyHandlerException_When_HandlerFailureIsRaised")]
    [InlineData(FailureMode.Synchronous)]
    [InlineData(FailureMode.Asynchronous)]
    [InlineData(FailureMode.Cancellation)]
    public async Task Should_RestartAfterAnyHandlerException_When_HandlerFailureIsRaised(
        FailureMode mode)
    {
        Exception failure = mode == FailureMode.Cancellation
            ? new OperationCanceledException("handler cancelled")
            : new InvalidOperationException("handler failure");
        var probe = new RestartProbe(failure);
        var failures = new List<ActorFailure>();

        await using var system = ActorSystem.Create(configuration =>
            configuration.WithFailureHandler(failures.Add));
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
        var failures = new List<ActorFailure>();
        var allFailures = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var factoryCalls = 0;

        await using var system = ActorSystem.Create(configuration =>
            configuration.WithFailureHandler(failure =>
            {
                failures.Add(failure);
                if (failures.Count == 2)
                {
                    allFailures.TrySetResult();
                }
            }));
        var reference = await system.SpawnAsync(
            "replacement-failure",
            () =>
            {
                if (Interlocked.Increment(ref factoryCalls) == 1)
                {
                    return new AlwaysFailingActor(messageFailure);
                }

                throw replacementFailure;
            });

        reference.Tell(1);
        reference.Tell(2);
        await allFailures.Task.WaitAsync(_testTimeout);
        await system.StopAsync(reference);

        Assert.Equal(2, failures.Count);
        Assert.Equal(typeof(int), failures[0].MessageType);
        Assert.Null(failures[1].MessageType);
        Assert.Same(messageFailure, failures[0].Exception);
        Assert.Same(replacementFailure, failures[1].Exception);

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

        await using var system = ActorSystem.Create(configuration =>
            configuration.WithFailureHandler(failures.Add));
        var reference = await system.SpawnAsync(
            "cleanup-restart",
            () => new CleanupFailureActor(probe, cleanupFailure));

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

        await using var system = ActorSystem.Create(configuration =>
            configuration.WithFailureHandler(_ => throw new Exception("callback failure")));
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
        var failures = new List<ActorFailure>();
        var allFailures = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);

        await using var system = ActorSystem.Create(configuration =>
            configuration.WithFailureHandler(failure =>
            {
                failures.Add(failure);
                if (failures.Count == 2)
                {
                    allFailures.TrySetResult();
                }
            }));
        var reference = await system.SpawnAsync(
            "readiness-failure",
            () => new ReplacementReadinessActor(probe, startupFailure));

        reference.Tell(1);
        reference.Tell(2);
        await allFailures.Task.WaitAsync(_testTimeout);
        await system.StopAsync(reference);

        Assert.Equal(2, failures.Count);
        Assert.Same(messageFailure, failures[0].Exception);
        Assert.Same(startupFailure, failures[1].Exception);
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
        var failures = new List<ActorFailure>();
        var allFailures = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        Actor? first = null;

        await using var system = ActorSystem.Create(configuration =>
            configuration.WithFailureHandler(failure =>
            {
                failures.Add(failure);
                if (failures.Count == 2)
                {
                    allFailures.TrySetResult();
                }
            }));
        var reference = await system.SpawnAsync(
            "reused-instance",
            () => first ??= new AlwaysFailingActor(messageFailure));

        reference.Tell(1);
        await allFailures.Task.WaitAsync(_testTimeout);
        await system.StopAsync(reference);

        Assert.Equal(2, failures.Count);
        Assert.IsType<InvalidOperationException>(failures[1].Exception);
        Assert.Null(failures[1].MessageType);

        var replacement = await system.SpawnAsync(
            "reused-instance",
            () => new EmptyActor());
        Assert.NotSame(reference, replacement);
    }

    [Fact(DisplayName = "Should_AllowRepeatedRestarts_When_EachReplacementReadies")]
    public async Task Should_AllowRepeatedRestarts_When_EachReplacementReadies()
    {
        var failure = new InvalidOperationException("repeat failure");
        var probe = new RestartProbe(failure);
        var failures = new List<ActorFailure>();

        await using var system = ActorSystem.Create(configuration =>
            configuration.WithFailureHandler(failures.Add));
        var reference = await system.SpawnAsync(
            "repeated-restart",
            () => new RepeatedFailureActor(probe));

        reference.Tell(1);
        reference.Tell(2);
        reference.Tell(3);
        reference.Tell(4);

        await probe.Handled.Task.WaitAsync(_testTimeout);

        Assert.Equal(4, probe.InstanceCount);
        Assert.Equal(3, failures.Count);
        Assert.Equal([4], probe.HandledValues);
    }

    private sealed class CleanupFailureActor : Actor
    {
        private readonly RestartProbe _probe;
        private readonly Exception _cleanupFailure;
        private readonly int _instance;

        public CleanupFailureActor(
            RestartProbe probe,
            Exception cleanupFailure)
        {
            _probe = probe;
            _cleanupFailure = cleanupFailure;
            _instance = probe.Constructed();
            Receive<int>(Handle);
        }

        protected override ValueTask PostStopAsync()
        {
            _probe.Cleaned(_instance);
            if (_instance == 1)
            {
                throw _cleanupFailure;
            }

            return ValueTask.CompletedTask;
        }

        private void Handle(int value)
        {
            if (_instance == 1)
            {
                throw _probe.Failure;
            }

            _probe.HandledValues.Add(value);
            _probe.Handled.TrySetResult();
        }
    }

    private sealed class ReplacementReadinessActor : Actor
    {
        private readonly RestartProbe _probe;
        private readonly Exception _startupFailure;
        private readonly int _instance;

        public ReplacementReadinessActor(
            RestartProbe probe,
            Exception startupFailure)
        {
            _probe = probe;
            _startupFailure = startupFailure;
            _instance = probe.Constructed();
            Receive<int>(Handle);
        }

        protected override ValueTask PreStartAsync(CancellationToken cancellationToken)
        {
            if (_instance == 2)
            {
                throw _startupFailure;
            }

            return ValueTask.CompletedTask;
        }

        protected override ValueTask PostStopAsync()
        {
            _probe.Cleaned(_instance);
            return ValueTask.CompletedTask;
        }

        private void Handle(int value)
        {
            if (_instance == 1)
            {
                throw _probe.Failure;
            }

            _probe.HandledValues.Add(value);
            _probe.Handled.TrySetResult();
        }
    }

    private sealed class AlwaysFailingActor : Actor
    {
        private readonly Exception _failure;

        public AlwaysFailingActor(Exception failure)
        {
            _failure = failure;
            Receive<int>(_ => throw _failure);
        }
    }

    private sealed class RepeatedFailureActor : Actor
    {
        private readonly RestartProbe _probe;
        private readonly int _instance;

        public RepeatedFailureActor(RestartProbe probe)
        {
            _probe = probe;
            _instance = probe.Constructed();
            Receive<int>(Handle);
        }

        private void Handle(int value)
        {
            if (_instance <= 3)
            {
                throw _probe.Failure;
            }

            _probe.HandledValues.Add(value);
            _probe.Handled.TrySetResult();
        }
    }

    private sealed class HandlerFailureActor : Actor
    {
        private readonly RestartProbe _probe;
        private readonly int _instance;
        private readonly FailureMode _mode;

        public HandlerFailureActor(RestartProbe probe, FailureMode mode)
        {
            _probe = probe;
            _mode = mode;
            _instance = probe.Constructed();
            if (_mode == FailureMode.Synchronous)
            {
                Receive<int>(HandleSync);
            }
            else
            {
                ReceiveAsync<int>(HandleAsync);
            }
        }

        private void HandleSync(int value)
        {
            if (_instance == 1)
            {
                throw _probe.Failure;
            }

            Record(value);
        }

        private async ValueTask HandleAsync(int value)
        {
            await Task.Yield();
            if (_instance == 1)
            {
                throw _probe.Failure;
            }

            Record(value);
        }

        private void Record(int value)
        {
            _probe.HandledValues.Add(value);
            _probe.Handled.TrySetResult();
        }
    }

    public enum FailureMode
    {
        Synchronous,
        Asynchronous,
        Cancellation
    }

    private sealed class CancellableReplacementActor : Actor
    {
        private readonly RestartProbe _probe;
        private readonly TaskCompletionSource _restartStarted;
        private readonly TaskCompletionSource _restartBlock = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly int _instance;

        public CancellableReplacementActor(
            RestartProbe probe,
            TaskCompletionSource restartStarted)
        {
            _probe = probe;
            _restartStarted = restartStarted;
            _instance = probe.Constructed();
            Receive<int>(Handle);
        }

        protected override async ValueTask PreStartAsync(
            CancellationToken cancellationToken)
        {
            if (_instance == 2)
            {
                _restartStarted.TrySetResult();
                await _restartBlock.Task.WaitAsync(cancellationToken);
            }
        }

        protected override ValueTask PostStopAsync()
        {
            _probe.Cleaned(_instance);
            return ValueTask.CompletedTask;
        }

        private void Handle(int value)
        {
            if (_instance == 1)
            {
                throw _probe.Failure;
            }

            _probe.HandledValues.Add(value);
            _probe.Handled.TrySetResult();
        }
    }

    private sealed class FailureTraceListener : TraceListener
    {
        public List<string> Messages { get; } = [];

        public override void Write(string? message)
        {
            if (message is not null)
            {
                Messages.Add(message);
            }
        }

        public override void WriteLine(string? message) => Write(message);

        public override void TraceEvent(
            TraceEventCache? eventCache,
            string source,
            TraceEventType eventType,
            int id,
            string? message) => Write(message);
    }

    private sealed class FailingOuterLoopCell : ActorCell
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

    private sealed class RestartActor : Actor
    {
        private readonly RestartProbe _probe;
        private readonly int _instance;
        private int _handledCount;

        public RestartActor(RestartProbe probe)
        {
            _probe = probe;
            _instance = probe.Constructed();
            Receive<int>(Handle);
        }

        protected override ValueTask PostStopAsync()
        {
            _probe.Cleaned(_instance);
            return ValueTask.CompletedTask;
        }

        private void Handle(int value)
        {
            _handledCount++;
            if (_instance == 1)
            {
                throw _probe.Failure;
            }

            Assert.Equal(1, _handledCount);
            _probe.HandledValues.Add(value);
            _probe.Handled.TrySetResult();
        }
    }

    private sealed class RestartProbe(Exception failure)
    {
        private int _instanceCount;

        public Exception Failure { get; } = failure;
        public List<string> Events { get; } = [];
        public List<int> HandledValues { get; } = [];
        public TaskCompletionSource Handled { get; } = NewSource();
        public int InstanceCount => Volatile.Read(ref _instanceCount);

        public int Constructed()
        {
            var instance = Interlocked.Increment(ref _instanceCount);
            Events.Add($"constructed:{instance}");
            return instance;
        }

        public void Cleaned(int instance) => Events.Add($"cleaned:{instance}");

        private static TaskCompletionSource NewSource() => new(
            TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
