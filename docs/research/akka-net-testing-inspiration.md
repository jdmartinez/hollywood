# Akka.NET testing inspiration for Hollywood

## Scope

This note reviews official Akka.NET test documentation and source code at commit [`5865803`](https://github.com/akkadotnet/akka.net/tree/586580306b7c36a6d764303d50ab3dc8eba2a4fb). It focuses on practices that fit Hollywood's local, asynchronous runtime.

## Main finding

Adopt Akka.NET's test boundaries and synchronization patterns. Do not copy its complete TestKit or dispatcher model.

Hollywood already follows several good patterns:

- Each test creates an isolated `ActorSystem`.
- Tests use public actor and system APIs.
- `TaskCompletionSource` objects provide explicit actor-side gates.
- Tests await readiness and cleanup instead of using fixed sleeps.
- Test actors and probes live in test code, not in the production API.

## What Akka.NET does

### 1. It tests actor behavior through probes

The official TestKit models one test procedure, one actor under test, and one receiving actor. The receiving actor stores messages for assertions. `ExpectMsg`, `ExpectNoMsg`, `ReceiveN`, `ReceiveWhile`, and `FishForMessage` cover positive, negative, batch, and filtered observations. [`Testing Actor Systems`](https://github.com/akkadotnet/akka.net/blob/586580306b7c36a6d764303d50ab3dc8eba2a4fb/docs/articles/actors/testing-actor-systems.md)

`TestProbe` is an actor reference with helpers to send, forward, reply, inspect the last sender, and assert received messages. [`TestProbe.cs`](https://github.com/akkadotnet/akka.net/blob/586580306b7c36a6d764303d50ab3dc8eba2a4fb/src/core/Akka.TestKit/TestProbe.cs)

**Use in Hollywood:** Keep the current public-seam tests. Add a small test-only probe when repeated message, sender, or reply assertions appear. Do not add a production probe API.

### 2. It uses scoped deadlines

`Within` creates a deadline for a scenario. Nested assertions can use the remaining time instead of restarting a new timeout for every step. `AwaitCondition` polls a condition. `AwaitAssert` retries an assertion until it succeeds or the deadline expires. [`TestKitBase_Within.cs`](https://github.com/akkadotnet/akka.net/blob/586580306b7c36a6d764303d50ab3dc8eba2a4fb/src/core/Akka.TestKit/TestKitBase_Within.cs), [`TestKitBase_AwaitConditions.cs`](https://github.com/akkadotnet/akka.net/blob/586580306b7c36a6d764303d50ab3dc8eba2a4fb/src/core/Akka.TestKit/TestKitBase_AwaitConditions.cs), and [`TestKitBase_AwaitAssert.cs`](https://github.com/akkadotnet/akka.net/blob/586580306b7c36a6d764303d50ab3dc8eba2a4fb/src/core/Akka.TestKit/TestKitBase_AwaitAssert.cs)

Akka.NET scales test durations with `akka.test.timefactor` for slower build agents. [`Reference.conf`](https://github.com/akkadotnet/akka.net/blob/586580306b7c36a6d764303d50ab3dc8eba2a4fb/src/core/Akka.TestKit/Internal/Reference.conf)

**Use in Hollywood:** Add one small test deadline helper when scenarios gain more steps. Keep explicit `TaskCompletionSource` signals as the first choice. Use polling only when no reliable completion signal exists. Consider a configurable test timeout if CI becomes slow.

### 3. It separates test levels

Akka.NET has tests for core actor behavior, TestKit behavior, documentation examples, and multi-node behavior. The TestKit project tests its own helpers. Core actor tests use TestKit for observable behavior. [`Akka.Tests`](https://github.com/akkadotnet/akka.net/tree/586580306b7c36a6d764303d50ab3dc8eba2a4fb/src/core/Akka.Tests), [`Akka.TestKit.Tests`](https://github.com/akkadotnet/akka.net/tree/586580306b7c36a6d764303d50ab3dc8eba2a4fb/src/core/Akka.TestKit.Tests), and [`Akka.Docs.Tests`](https://github.com/akkadotnet/akka.net/tree/586580306b7c36a6d764303d50ab3dc8eba2a4fb/src/core/Akka.Docs.Tests)

`AkkaSpec` creates an isolated system, configures test defaults, waits for its test actor to start, and shuts the system down during teardown. [`AkkaSpec.cs`](https://github.com/akkadotnet/akka.net/blob/586580306b7c36a6d764303d50ab3dc8eba2a4fb/src/core/Akka.Tests.Shared.Internals/AkkaSpec.cs) and [`TestKit.cs`](https://github.com/akkadotnet/akka.net/blob/586580306b7c36a6d764303d50ab3dc8eba2a4fb/src/contrib/testkits/Akka.TestKit.Xunit2/TestKit.cs)

**Use in Hollywood:** Keep one `Hollywood.Tests` project while the runtime is small. Split test projects only when a separate internal test boundary or package test suite appears. Continue using `await using var system = ActorSystem.Create()` in each test.

### 4. It verifies logs through an event filter

Akka.NET routes test logs through `TestEventListener`. `EventFilter` can assert the number and shape of expected log events. [`EventFilterFactory.cs`](https://github.com/akkadotnet/akka.net/blob/586580306b7c36a6d764303d50ab3dc8eba2a4fb/src/core/Akka.TestKit/EventFilter/EventFilterFactory.cs) and [`EventFilterTestBase.cs`](https://github.com/akkadotnet/akka.net/blob/586580306b7c36a6d764303d50ab3dc8eba2a4fb/src/core/Akka.TestKit.Tests/TestEventListenerTests/EventFilterTestBase.cs)

**Use in Hollywood:** When failure observers or structured logging become public behavior, add a test listener or observer seam. Assert required severity and fields. Do not make tests depend on console text.

### 5. It has a virtual scheduler

`TestScheduler` stores scheduled work and releases it only when the test calls `Advance` or `AdvanceTo`. The tests verify no early delivery, same-time ordering, repetition, and cancellation without waiting for wall-clock time. [`TestScheduler.cs`](https://github.com/akkadotnet/akka.net/blob/586580306b7c36a6d764303d50ab3dc8eba2a4fb/src/core/Akka.TestKit/TestScheduler.cs) and [`TestSchedulerTests.cs`](https://github.com/akkadotnet/akka.net/blob/586580306b7c36a6d764303d50ab3dc8eba2a4fb/src/core/Akka.TestKit.Tests/TestSchedulerTests.cs)

**Use in Hollywood:** Add a manual clock or scheduler only when Hollywood adds timers or scheduled messages. Do not add one for current mailbox tests. Use explicit gates for current lifecycle tests.

### 6. It provides a synchronous unit-test actor reference

`TestActorRef` uses `CallingThreadDispatcher` and exposes the underlying actor for single-threaded unit tests. The official source warns that this is a special tool for single-threaded tests. [`TestActorRef.cs`](https://github.com/akkadotnet/akka.net/blob/586580306b7c36a6d764303d50ab3dc8eba2a4fb/src/core/Akka.TestKit/TestActorRef.cs) and [`ActorCellSpec.cs`](https://github.com/akkadotnet/akka.net/blob/586580306b7c36a6d764303d50ab3dc8eba2a4fb/src/core/Akka.Tests/Actor/ActorCellSpec.cs)

**Use in Hollywood:** Do not expose the actor instance or add a synchronous production dispatcher. Hollywood's contract hides actor state and depends on awaited work. If a pure behavior object needs unit tests later, test that object separately.

### 7. It uses process barriers for distributed tests

Akka.NET's multi-node test adapter uses role-specific processes, barriers, simulated transport failures, and per-node logs. [`Multi-Node Testing`](https://github.com/akkadotnet/akka.net/blob/586580306b7c36a6d764303d50ab3dc8eba2a4fb/docs/articles/testing/multi-node-testing.md)

**Use in Hollywood:** Ignore this until remoting or clustering exists. For a future distributed runtime, use explicit role names and barriers rather than sleeps or guessed network timing.

## Recommended Hollywood test plan

### Keep now

1. Keep public behavior tests for `SpawnAsync`, `Tell`, `StopAsync`, disposal, sender context, and actor behavior.
2. Keep one actor system per test and await system cleanup.
3. Use explicit probes and `TaskCompletionSource` gates for message start, message completion, startup release, and cleanup release.
4. Assert negative behavior only after a terminal signal, such as stopped-cell completion.
5. Keep each acceptance scenario small and name it with the expected behavior and condition.

### Add next

1. Add a test-only `Probe` helper when current probe classes begin to duplicate message and sender capture.
2. Add a scoped deadline helper for multi-step lifecycle tests.
3. Add tests for failure reporting through a stable observer seam instead of `Trace` output.
4. Add a manual scheduler only with a timer feature.
5. Add a narrow internal gate test only when public tests cannot observe both sides of a race.

## Do not copy

- Do not add the complete Akka.NET TestKit as a dependency for the current local runtime.
- Do not add `TestActorRef`-style access to actor instances.
- Do not replace explicit lifecycle gates with sleeps or polling.
- Do not add a dispatcher abstraction only to support tests.
- Do not add multi-node infrastructure before remoting exists.
