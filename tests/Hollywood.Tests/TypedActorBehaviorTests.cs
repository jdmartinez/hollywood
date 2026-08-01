#nullable enable

using System.Collections.Concurrent;
using System.Diagnostics;

namespace Hollywood.Tests;

public sealed class TypedActorBehaviorTests
{
    private static readonly TimeSpan _testTimeout = TimeSpan.FromSeconds(5);

    [Fact(DisplayName = "Should_InvokeFirstCompatibleHandler_When_HandlersOverlap")]
    public async Task Should_InvokeFirstCompatibleHandler_When_HandlersOverlap()
    {
        await using var system = ActorSystem.Create();
        var probe = new HandlerProbe();
        var reference = await system.SpawnAsync(
            "ordered-behavior",
            () => new OrderedBehaviorActor(probe));

        reference.Tell(new ConcreteMessage());

        Assert.Equal("interface", await probe.Handled.Task.WaitAsync(_testTimeout));
        Assert.Equal(["interface"], probe.Values);
    }

    [Fact(DisplayName = "Should_AwaitAsyncHandler_When_SelectingNextMessage")]
    public async Task Should_AwaitAsyncHandler_When_SelectingNextMessage()
    {
        await using var system = ActorSystem.Create();
        var probe = new AsyncHandlerProbe();
        var reference = await system.SpawnAsync(
            "async-behavior",
            () => new AsyncBehaviorActor(probe));

        reference.Tell(1);
        await probe.FirstStarted.Task.WaitAsync(_testTimeout);
        reference.Tell(2);

        Assert.Equal([1], probe.Values);
        Assert.False(probe.SecondHandled.Task.IsCompleted);

        probe.ReleaseFirst.TrySetResult();
        await probe.Completed.Task.WaitAsync(_testTimeout);
        Assert.Equal([1, 2], probe.Values);
    }

    [Fact(DisplayName = "Should_RejectDuplicateHandlerTypes_When_RegisteringAnyHandlerForm")]
    public void Should_RejectDuplicateHandlerTypes_When_RegisteringAnyHandlerForm()
    {
        Assert.Throws<InvalidOperationException>(() =>
            new DuplicateBehaviorActor(firstAsync: true, secondAsync: false));
    }

    [Fact(DisplayName = "Should_RejectRegistrationAfterObjectHandler_When_ObjectHandlerIsRegistered")]
    public void Should_RejectRegistrationAfterObjectHandler_When_ObjectHandlerIsRegistered()
    {
        Assert.Throws<InvalidOperationException>(
            () => new ObjectBehaviorActor(false));
        Assert.Throws<InvalidOperationException>(
            () => new ObjectBehaviorActor(true));
    }

    [Fact(DisplayName = "Should_RejectNullHandlers_When_RegisteringHandler")]
    public void Should_RejectNullHandlers_When_RegisteringHandler()
    {
        Assert.Throws<ArgumentNullException>(() => new NullBehaviorActor(false));
        Assert.Throws<ArgumentNullException>(() => new NullBehaviorActor(true));
    }

    [Fact(DisplayName = "Should_RejectDirectRegistrationOutsideConstruction_When_ActorIsRunning")]
    public async Task Should_RejectDirectRegistrationOutsideConstruction_When_ActorIsRunning()
    {
        await using var system = ActorSystem.Create();
        var probe = new HandlerProbe();
        var reference = await system.SpawnAsync(
            "late-registration",
            () => new LateRegistrationActor(probe));

        reference.Tell("message");

        var failure = await probe.Failure.Task.WaitAsync(_testTimeout);
        Assert.IsType<InvalidOperationException>(failure);
    }

    [Fact(DisplayName = "Should_RejectDirectRegistrationOutsideConstruction_When_StartupRuns")]
    public async Task Should_RejectDirectRegistrationOutsideConstruction_When_StartupRuns()
    {
        await using var system = ActorSystem.Create();

        await Assert.ThrowsAsync<InvalidOperationException>(() => system.SpawnAsync(
            "startup-registration",
            () => new StartupRegistrationActor()));
    }

    [Fact(DisplayName = "Should_ReplaceCompleteHandlerSet_When_BecomeRunsDuringConstruction")]
    public async Task Should_ReplaceCompleteHandlerSet_When_BecomeRunsDuringConstruction()
    {
        await using var system = ActorSystem.Create();
        var probe = new BehaviorProbe();
        var reference = await system.SpawnAsync(
            "constructor-behavior",
            () => new BecomeActor(probe, BecomePhase.Construction));

        reference.Tell("old");
        reference.Tell(42);

        await probe.NewHandler.Task.WaitAsync(_testTimeout);
        Assert.False(probe.OldHandler.Task.IsCompleted);
    }

    [Fact(DisplayName = "Should_UseReplacementForLaterMessages_When_BecomeRunsDuringMessage")]
    public async Task Should_UseReplacementForLaterMessages_When_BecomeRunsDuringMessage()
    {
        await using var system = ActorSystem.Create();
        var probe = new BehaviorProbe();
        var reference = await system.SpawnAsync(
            "message-behavior",
            () => new BecomeActor(probe, BecomePhase.Message));

        reference.Tell("switch");
        await probe.Switched.Task.WaitAsync(_testTimeout);
        reference.Tell(42);

        await probe.NewHandler.Task.WaitAsync(_testTimeout);
        Assert.False(probe.OldHandler.Task.IsCompleted);
    }

    [Fact(DisplayName = "Should_ReplaceBehaviorBeforeMessages_When_BecomeRunsDuringStartup")]
    public async Task Should_ReplaceBehaviorBeforeMessages_When_BecomeRunsDuringStartup()
    {
        await using var system = ActorSystem.Create();
        var probe = new BehaviorProbe();
        var reference = await system.SpawnAsync(
            "startup-behavior",
            () => new BecomeActor(probe, BecomePhase.Startup));

        reference.Tell(42);

        await probe.NewHandler.Task.WaitAsync(_testTimeout);
        Assert.False(probe.OldHandler.Task.IsCompleted);
    }

    [Fact(DisplayName = "Should_DoNothing_When_BecomeRunsDuringCleanup")]
    public async Task Should_DoNothing_When_BecomeRunsDuringCleanup()
    {
        await using var system = ActorSystem.Create();
        var probe = new BehaviorProbe();
        var reference = await system.SpawnAsync(
            "cleanup-behavior",
            () => new BecomeActor(probe, BecomePhase.Cleanup));

        await system.StopAsync(reference);

        Assert.False(probe.ConfigurationRan);
    }

    [Fact(DisplayName = "Should_ReportUnhandledMessagesOnceAndContinue_When_MessageIsUnmatchedOrExplicitlyUnhandled")]
    public async Task Should_ReportUnhandledMessagesOnceAndContinue_When_MessageIsUnmatchedOrExplicitlyUnhandled()
    {
        var listener = new RecordingTraceListener();
        Trace.Listeners.Add(listener);

        try
        {
            await using var system = ActorSystem.Create();
            var probe = new HandlerProbe();
            var reference = await system.SpawnAsync(
                "unhandled-behavior",
                () => new UnhandledBehaviorActor(probe));

            reference.Tell("secret payload");
            reference.Tell(42);

            await probe.Handled.Task.WaitAsync(_testTimeout);
            var warnings = listener.Messages
                .Where(message => message.Contains("unhandled-behavior", StringComparison.Ordinal))
                .ToArray();

            Assert.Equal(2, warnings.Length);
            Assert.Contains(warnings, message => message.Contains("System.String", StringComparison.Ordinal));
            Assert.Contains(warnings, message => message.Contains("System.Int32", StringComparison.Ordinal));
            Assert.DoesNotContain(warnings, message => message.Contains("secret payload", StringComparison.Ordinal));
        }
        finally
        {
            Trace.Listeners.Remove(listener);
        }
    }

    private sealed class OrderedBehaviorActor : Actor
    {
        public OrderedBehaviorActor(HandlerProbe probe)
        {
            Receive<IMessage>(_ => probe.Record("interface"));
            Receive<BaseMessage>(_ => probe.Record("base"));
            Receive<ConcreteMessage>(_ => probe.Record("concrete"));
        }
    }

    private sealed class AsyncBehaviorActor : Actor
    {
        public AsyncBehaviorActor(AsyncHandlerProbe probe)
        {
            ReceiveAsync<int>(async value =>
            {
                probe.Values.Add(value);
                if (value == 1)
                {
                    probe.FirstStarted.TrySetResult();
                    await probe.ReleaseFirst.Task;
                }

                if (value == 2)
                {
                    probe.SecondHandled.TrySetResult();
                }

                if (probe.Values.Count == 2)
                {
                    probe.Completed.TrySetResult();
                }
            });
        }
    }

    private sealed class DuplicateBehaviorActor : Actor
    {
        public DuplicateBehaviorActor(bool firstAsync, bool secondAsync)
        {
            if (firstAsync)
            {
                ReceiveAsync<int>(_ => ValueTask.CompletedTask);
            }
            else
            {
                Receive<int>(_ => { });
            }

            if (secondAsync)
            {
                ReceiveAsync<int>(_ => ValueTask.CompletedTask);
            }
            else
            {
                Receive<int>(_ => { });
            }
        }
    }

    private sealed class ObjectBehaviorActor : Actor
    {
        public ObjectBehaviorActor(bool asyncHandler)
        {
            if (asyncHandler)
            {
                ReceiveAsync<object>(_ => ValueTask.CompletedTask);
            }
            else
            {
                Receive<object>(_ => { });
            }

            Receive<int>(_ => { });
        }
    }

    private sealed class NullBehaviorActor : Actor
    {
        public NullBehaviorActor(bool asyncHandler)
        {
            if (asyncHandler)
            {
                ReceiveAsync<string>(null!);
            }
            else
            {
                Receive<string>(null!);
            }
        }
    }

    private sealed class LateRegistrationActor : Actor
    {
        public LateRegistrationActor(HandlerProbe probe)
        {
            Receive<string>(_ =>
            {
                try
                {
                    Receive<int>(_ => { });
                }
                catch (Exception exception)
                {
                    probe.Failure.TrySetResult(exception);
                }
            });
        }
    }

    private sealed class StartupRegistrationActor : Actor
    {
        protected override ValueTask PreStartAsync(CancellationToken cancellationToken)
        {
            Receive<int>(_ => { });
            return ValueTask.CompletedTask;
        }
    }

    private sealed class BecomeActor : Actor
    {
        private readonly BehaviorProbe _probe;
        private readonly BecomePhase _phase;

        public BecomeActor(BehaviorProbe probe, BecomePhase phase)
        {
            _probe = probe;
            _phase = phase;
            Receive<string>(HandleString);

            if (_phase == BecomePhase.Construction)
            {
                Become(ConfigureNewHandler);
            }
        }

        protected override ValueTask PreStartAsync(CancellationToken cancellationToken)
        {
            if (_phase == BecomePhase.Startup)
            {
                Become(ConfigureNewHandler);
            }

            return ValueTask.CompletedTask;
        }

        protected override ValueTask PostStopAsync()
        {
            if (_phase == BecomePhase.Cleanup)
            {
                Become(() => _probe.ConfigurationRan = true);
            }

            return ValueTask.CompletedTask;
        }

        private void HandleString(string message)
        {
            if (_phase == BecomePhase.Message)
            {
                _probe.Switched.TrySetResult();
                Become(ConfigureNewHandler);
                return;
            }

            _probe.OldHandler.TrySetResult();
        }

        private void ConfigureNewHandler()
        {
            Receive<int>(_ => _probe.NewHandler.TrySetResult());
        }
    }

    private sealed class UnhandledBehaviorActor : Actor
    {
        public UnhandledBehaviorActor(HandlerProbe probe)
        {
            Receive<int>(_ =>
            {
                Unhandled(42);
                Unhandled(42);
                probe.Handled.TrySetResult("handled");
            });
        }
    }

    private sealed class HandlerProbe
    {
        public TaskCompletionSource<string> Handled { get; } = NewSource<string>();
        public TaskCompletionSource<Exception> Failure { get; } = NewSource<Exception>();
        public List<string> Values { get; } = [];

        public void Record(string value)
        {
            Values.Add(value);
            Handled.TrySetResult(value);
        }
    }

    private sealed class AsyncHandlerProbe
    {
        public TaskCompletionSource FirstStarted { get; } = NewSource();
        public TaskCompletionSource ReleaseFirst { get; } = NewSource();
        public TaskCompletionSource SecondHandled { get; } = NewSource();
        public TaskCompletionSource Completed { get; } = NewSource();
        public List<int> Values { get; } = [];
    }

    private sealed class BehaviorProbe
    {
        public TaskCompletionSource OldHandler { get; } = NewSource();
        public TaskCompletionSource NewHandler { get; } = NewSource();
        public TaskCompletionSource Switched { get; } = NewSource();
        public bool ConfigurationRan { get; set; }
    }

    private enum BecomePhase
    {
        Construction,
        Startup,
        Message,
        Cleanup
    }

    private interface IMessage
    {
    }

    private class BaseMessage
    {
    }

    private sealed class ConcreteMessage : BaseMessage, IMessage
    {
    }

    private sealed class RecordingTraceListener : TraceListener
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public override void Write(string? message) => Add(message);

        public override void WriteLine(string? message) => Add(message);

        public override void TraceEvent(
            TraceEventCache? eventCache,
            string source,
            TraceEventType eventType,
            int id,
            string? message)
        {
            Add(message);
        }

        private void Add(string? message)
        {
            if (message is not null)
            {
                Messages.Enqueue(message);
            }
        }
    }

    private static TaskCompletionSource NewSource() => new(
        TaskCreationOptions.RunContinuationsAsynchronously);

    private static TaskCompletionSource<T> NewSource<T>() => new(
        TaskCreationOptions.RunContinuationsAsynchronously);
}
