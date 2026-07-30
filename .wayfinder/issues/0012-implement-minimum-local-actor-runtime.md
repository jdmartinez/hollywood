---
id: WF-0012
title: Implement a minimum local actor runtime
status: open
labels:
  - ready-for-agent
assignee:
parent: "[Specify a minimum local actor runtime](0001-specify-minimum-local-actor-runtime.md)"
blocked_by:
  - "[Align the accepted ADR with final decisions](0011-align-the-accepted-adr-with-final-decisions.md)"
---

## Problem Statement

Application developers need local actors for C# on .NET 10. Each actor must keep mutable state and one active behaviour. Each actor must process one message at a time.

Akka.NET supplies these functions with distributed and advanced functions that this project does not need. A separate implementation for each application service would repeat identity, mailbox, restart, cancellation, and shutdown logic.

The project needs stable actor references, predictable lifecycle rules, explicit snapshot persistence, Hosting integration, and optional actor observability. The public interface must hide lifecycle and monitoring coordination.

## Solution

Provide three `net10.0` packages named `Hollywood`, `Hollywood.Hosting`, and `Hollywood.Monitoring`. Publish all three packages with one matching version.

`Hollywood` provides the local actor runtime, snapshots, shared configuration, and a typed `ActorRegistry`. It uses standard .NET runtime APIs and has no package dependencies.

`Hollywood.Hosting` provides `AddHollywood`, ordered actor startup, dependency injection (DI), registry publication, and host shutdown. It depends on `Hollywood` and `Microsoft.Extensions.Hosting.Abstractions` version `10.0.0`.

`Hollywood.Monitoring` provides optional OpenTelemetry-compatible traces and metrics. It also provides correlated runtime logs during Hosting use. Package installation alone changes no runtime behaviour.

One selected actor cell owns each actor identity. A restart keeps the cell, reference, name, and mailbox. It replaces only the actor instance.

Applications provide storage adapters through `IActorStateStore`. Actors save immutable snapshots and restore their own state. The runtime treats stream objects as ordinary `Ask<T>` responses.

## User Stories

1. As an application developer, I want to spawn an actor with a required name, so that the actor has a stable identity.
2. As an application developer, I want actor names to use ordinal case-sensitive comparison, so that `Counter` and `counter` remain different identities.
3. As an application developer, I want duplicate actor names rejected before factory execution, so that one name identifies one active actor.
4. As an application developer, I want a stopped actor name released, so that I can create a new identity with that name.
5. As an application developer, I want old actor references to remain stopped after name reuse, so that stale references cannot control a new identity.
6. As an actor author, I want an opaque actor reference, so that callers cannot access mutable actor state directly.
7. As an actor author, I want a stable `Self` reference, so that the actor keeps its identity across restart.
8. As an actor author, I want `ActorRefs.Nobody` to represent no sender, so that sender access never returns null.
9. As an application developer, I want `Tell` to return after queueing a message, so that sending does not wait for actor work.
10. As an application developer, I want each mailbox to process one message at a time, so that actor state does not need locks.
11. As an application developer, I want first-in, first-out (FIFO) delivery for each sender and receiver pair, so that related commands keep their order.
12. As an application developer, I want concurrent senders to operate without a global order guarantee, so that the runtime does not add unnecessary coordination.
13. As an actor author, I want `Sender` to identify the envelope sender during message handling, so that I can send a response.
14. As an actor author, I want one-argument `Tell` to use `Self` during active actor work, so that actor-to-actor messages preserve their source.
15. As an actor author, I want detached work to lose the active actor invocation, so that it cannot use stale actor context.
16. As an actor author, I want invalid detached actor operations rejected, so that delayed work cannot mutate an actor incarnation.
17. As an actor author, I want to replace the active behaviour with `Become`, so that later messages can use a new behaviour.
18. As an actor author, I want restart to restore the constructor-registered behaviour before recovery, so that failed behaviour changes do not leak.
19. As an actor author, I want unsupported messages recorded as warnings, so that I can diagnose protocol mismatches without restarting the actor.
20. As an application developer, I want `Ask<T>` to return the first response, so that one request has one result.
21. As an application developer, I want every ask to require a cancellation token, so that waits have explicit caller control.
22. As an application developer, I want ask cancellation to stop only my wait, so that cancellation does not alter actor work.
23. As an application developer, I want a wrong ask response type to fault with `InvalidCastException`, so that protocol errors are visible.
24. As an application developer, I want later ask responses discarded, so that one actor cannot settle one ask more than once.
25. As an application developer, I want concurrent asks isolated, so that each caller receives only its own response.
26. As an application developer, I want tells and asks to use the same mailbox priority, so that request type does not reorder work.
27. As an API developer, I want `IAsyncEnumerable<T>` responses returned unchanged, so that my application owns Server-Sent Events (SSE) stream behaviour.
28. As an API developer, I want `ChannelReader<T>` responses returned unchanged, so that my application owns channel lifecycle behaviour.
29. As an actor author, I want `PreStartAsync` before recovery and message processing, so that each incarnation can initialise dependencies first.
30. As an actor author, I want startup messages queued but not processed before readiness, so that initialisation remains ordered.
31. As an application developer, I want `SpawnAsync` to complete only after startup and recovery, so that the returned reference is ready.
32. As an application developer, I want initial startup failures returned directly, so that host and caller failure handling sees the original exception.
33. As an application developer, I want failed spawns to release their names, so that a later spawn can retry.
34. As an actor author, I want each failed message discarded, so that side effects are not repeated automatically.
35. As an actor author, I want the failed actor instance cleaned before replacement, so that incarnation-owned resources do not overlap.
36. As an application developer, I want restart to keep the actor reference and pending mailbox, so that callers do not need to rediscover the actor.
37. As an application developer, I want restart to use a fresh actor instance, so that failed mutable state does not survive.
38. As an application developer, I want repeated successful restarts without a configured limit, so that transient message failures do not exhaust a hidden retry policy.
39. As an application developer, I want replacement startup or recovery failure to stop the actor permanently, so that the runtime does not enter an uncontrolled restart loop.
40. As an application developer, I want unexpected actor-loop failure to stop the identity permanently, so that no mailbox accepts messages without a reader.
41. As an actor author, I want protected `Stop` to request self-stop without waiting, so that self-stop cannot deadlock.
42. As an application developer, I want external stop to finish the selected message and discard later messages, so that stop has a deterministic boundary.
43. As an application developer, I want repeated stop and disposal operations to be idempotent, so that cleanup code can call them safely.
44. As a host operator, I want system shutdown to stop all actors in parallel, so that independent cleanup does not become sequential.
45. As an application developer, I want a reserved spawn to finish during shutdown, so that an accepted spawn has one deterministic result.
46. As an actor author, I want `PostStopAsync` to run for stop, restart, shutdown, and failed startup cleanup, so that I can release incarnation-owned resources.
47. As an actor author, I want cleanup failures reported without blocking cleanup, so that one hook cannot leave runtime resources active.
48. As an actor author, I want explicit snapshot saves during message processing, so that I control durable state boundaries.
49. As an actor author, I want snapshot recovery before normal messages, so that actor state is ready before work starts.
50. As an actor author, I want snapshot keys to use exact actor names, so that snapshot identity matches actor identity.
51. As an actor author, I want a failed save to restart from the last confirmed snapshot, so that unconfirmed state does not become durable state.
52. As an actor author, I want a successful save retained after later message failure, so that confirmed state survives restart.
53. As an actor author, I want incompatible snapshots to fail recovery, so that invalid state does not enter the actor.
54. As a storage adapter author, I want a storage-independent snapshot contract, so that I can use the application's existing storage system.
55. As a storage adapter author, I want one current snapshot for each key, so that the runtime does not require event history.
56. As an application developer, I want selected actors published by role key, so that application services do not use name lookup.
57. As an application developer, I want role keys unconstrained by actor type, so that a key can represent an application role.
58. As an application developer, I want missing and duplicate registry keys reported immediately, so that host configuration errors are visible.
59. As a host operator, I want host-configured actors started in declaration order, so that later actors can use earlier registry entries.
60. As a host operator, I want host startup to wait for all configured actors, so that endpoints do not use actors before readiness.
61. As a host operator, I want configured actor failure to fail host startup, so that the host does not run with an incomplete actor set.
62. As a host operator, I want host shutdown to wait for actor cleanup, so that process shutdown does not abandon actor resources.
63. As an application developer, I want constructor injection for actors, so that actors can use registered singleton and transient dependencies.
64. As an actor author, I want to own actor-lifetime scopes, so that scoped dependencies follow actor incarnation lifetime.
65. As an actor author, I want to own per-message scopes, so that short-lived resources are disposed after each message.
66. As a package consumer, I want the core package to have no package dependencies, so that local actor use does not require Hosting.
67. As a package consumer, I want Hosting integration in a separate package, so that I add DI and host lifecycle support only when required.
68. As a package consumer, I want all packages to use one version, so that their internal activation contract stays compatible.
69. As a maintainer, I want internal cells, mailboxes, envelopes, and invocation context hidden, so that implementation changes do not expand the public contract.
70. As a maintainer, I want one failure callback with trace fallback, so that failures are observable without an observability framework.
71. As a maintainer, I want package artefact checks, so that published dependencies and public surfaces match the source design.
72. As a maintainer, I want deterministic lifecycle race tests, so that stop and restart rules do not depend on timing.
73. As an actor author, I want to register synchronous typed message handlers with `Receive<T>`, so that I do not write a manual type switch.
74. As an actor author, I want to register awaited asynchronous typed message handlers with `ReceiveAsync<T>`, so that one actor still processes one message at a time.
75. As an actor author, I want compatible handlers checked in registration order, so that interface and base-type handlers have deterministic priority.
76. As an actor author, I want duplicate handler types and registrations after `Receive<object>` or `ReceiveAsync<object>` rejected, so that unreachable handlers fail during configuration.
77. As an operator, I want optional traces, metrics, and correlated records, so that I can observe actor work without changing actor code.
78. As a package consumer, I want monitoring activation before system creation, so that package installation alone has no runtime cost.
79. As an operator, I want trace context and baggage to cross local mailboxes, so that nested actor work stays correlated.
80. As an operator, I want fixed low-cardinality metrics, so that actor names do not create unbounded metric series.
81. As a security reviewer, I want signals to exclude payloads and message text, so that observability does not disclose message data.
82. As a direct runtime user, I want the same traces and metrics as Hosting users, so that Hosting is not required for telemetry.
83. As a Hosting user, I want standard `ILogger` filtering and OpenTelemetry subscription, so that the application retains observability policy.
84. As a performance reviewer, I want normal and dormant fast paths to make no monitoring allocations, so that optional monitoring does not tax inactive work.

## Implementation Decisions

- Target C# on .NET 10. Publish `Hollywood`, `Hollywood.Hosting`, and `Hollywood.Monitoring` as `net10.0` packages.
- Use the `Hollywood` namespace for core, registry, snapshot, and configuration types. Use `Hollywood.Hosting` and `Hollywood.Monitoring` for their package types.
- Keep `Actor`, `IActorRef`, `ActorRefs`, `ActorSystem`, `ActorFailure`, `ActorRegistry`, `SnapshotActor`, `SnapshotResult`, `IActorStateStore`, and `HollywoodConfigurationBuilder` in `Hollywood`.
- Keep `HollywoodHostingExtensions` as the only public Hosting type. Keep the hosted service and declarations internal.
- Give `Actor` protected `Self` and `Sender` properties. Give it protected `PreStartAsync(CancellationToken)`, `Receive<T>(Action<T>)`, `ReceiveAsync<T>(Func<T, ValueTask>)`, `Become(Action)`, `Stop()`, `Unhandled(object)`, and parameterless `PostStopAsync()` members.
- Give `IActorRef` a `Name` property, one-argument and explicit-sender `Tell` overloads, and `Ask<T>(object, CancellationToken)`.
- Give `ActorSystem` a static `Create(Action<HollywoodConfigurationBuilder>?)` operation. Keep its constructor internal. Give it factory spawn, two generic spawn, stop, and asynchronous disposal operations.
- Give `HollywoodConfigurationBuilder` an internal constructor and no `Build` operation. Give it `WithStateStore` and `WithFailureHandler` replacement operations.
- Define the first generic spawn overload as actor name plus an optional cancellation token. Define the second as actor name, `object?[]` explicit arguments, and an optional cancellation token. Put the token last and do not use `params`.
- Give `ActorRegistry` `Register<TKey>`, `Get<TKey>`, and `TryGet<TKey>` operations without an actor-type constraint on `TKey`.
- Give `SnapshotActor` protected `SaveAsync` and abstract `RestoreAsync` operations. Give `SnapshotResult` only `Found` and `NotFound` results.
- Give `IActorStateStore` `LoadAsync` and `SaveAsync` operations with string keys and optional cancellation tokens.
- Give `HollywoodHostingExtensions` one `AddHollywood` operation with a shared configuration callback. Give it actor-type and role-key `AddActor` extensions on `HollywoodConfigurationBuilder`.
- Run direct and Hosting configuration callbacks before system creation or service registration. Propagate callback failures unchanged. Leave no system or partial registrations.
- Give `Hollywood` no `PackageReference`. Use the standard .NET runtime only.
- Give `Hollywood.Hosting` one direct external package dependency: `Microsoft.Extensions.Hosting.Abstractions` version `10.0.0`.
- Make `Hollywood.Hosting` depend on the exact packed version of `Hollywood`.
- Give `Hollywood.Monitoring` direct dependencies on exact-version `Hollywood`, `OpenTelemetry` version `1.17.0`, and `Microsoft.Extensions.Logging.Abstractions` version `10.0.0`.
- Do not let `Hollywood.Monitoring` depend on `Hollywood.Hosting`. Do not reference ASP.NET Core, Amazon Web Services (AWS), a storage software development kit (SDK), an exporter, or another unapproved package.
- Publish all three packages with one matching version.
- Model each actor identity with one stable `ActorCell`, one stable actor reference, one required name, one mailbox, and one retained factory description.
- Keep `ActorCell`, `Mailbox`, `Envelope`, concrete actor references, ask reply references, and `ActorInvocation` internal.
- Use one unbounded `Channel<Envelope>` for each mailbox. Give the mailbox one reader and a narrow internal interface.
- Use one asynchronous actor loop as the owner of construction, recovery, message processing, restart, and cleanup phases.
- Use three shared lifecycle states: accepting, stopping, and stopped.
- Use one cell gate only for the race between stop and selection of the next envelope.
- Keep one outer loop guard. An unexpected loop failure reports once and permanently stops the identity.
- Validate actor names before factory execution. Reject null, empty, whitespace-only, padded, and `$nobody` names.
- Preserve every accepted name exactly. Use ordinal, case-sensitive name ownership.
- Reserve a name before factory work. Release it exactly once after failed spawn or completed stop.
- Use reference equality for actor identity. A later spawn with a released name creates a new reference.
- Expose protected `Self` and `Sender` on `Actor`. Return `ActorRefs.Nobody` when no message invocation supplies a sender.
- Use one internal invalidatable `AsyncLocal<ActorInvocation>` for implicit sender and protected actor-operation validation.
- Let one-argument `Tell` use current `Self` only during active runtime-owned actor work. Use `Nobody` outside that work.
- Reject null messages and null explicit senders before queueing work. Reject null receive handlers and null `Become` configuration actions during behaviour configuration.
- Make `Tell` queue one envelope and return without waiting for actor processing.
- Process envelopes serially. Preserve FIFO order for each sender and receiver pair. Define no total order for concurrent senders.
- Build the initial behaviour from the typed handlers that the actor registers during construction.
- Let `Receive<T>` register one synchronous handler. Let `ReceiveAsync<T>` register one asynchronous handler that the cell awaits before it processes the next message.
- Match handlers when their registered type is assignable from the message runtime type. Check handlers in registration order. Let the first compatible handler handle the message.
- Reject a null handler and a duplicate registered type. Reject all registrations after an unconditional `Receive<object>` or `ReceiveAsync<object>` registration.
- Permit direct handler registration only during actor construction. Permit handler registration inside the configuration action supplied to `Become`.
- Let `Become(Action)` build and select a complete replacement handler set for later messages. Permit `Become` during construction, `PreStartAsync`, recovery, and message processing. Give it no effect during `PostStopAsync`.
- Make protected `Stop` valid only during message processing. Give it no effect during `PostStopAsync`.
- Automatically call `Unhandled` when no registered handler matches. Make `Unhandled` write one warning with actor name, actor type, and message type. Exclude payload and sender.
- Do not add a `ReceiveActor` class, predicates, `ReceiveAny`, runtime `Type` overloads, boolean-returning handlers, behaviour stacks, or `Unbecome`.
- Require a non-optional cancellation token for every `Ask<T>`. Do not add a timeout parameter or default timeout.
- Give each ask one private reply reference. Let the first response or cancellation event settle the ask.
- Complete an ask when the first response is assignable to `T`. Fault it with `InvalidCastException` for another type.
- Discard all later ask responses. Keep concurrent reply references isolated.
- Prevent queueing when the ask token is already cancelled. Later cancellation affects only the caller's wait.
- Let asks to `Nobody`, stopping references, and stopped references wait until caller cancellation.
- Treat `IAsyncEnumerable<T>` and `ChannelReader<T>` as ordinary response objects. Do not manage their lifecycle.
- Run `PreStartAsync` after construction and before snapshot load for every incarnation.
- Complete `SpawnAsync` only after construction, `PreStartAsync`, and initial recovery succeed.
- Permit messages through `Self` during startup. Queue them without selecting them before readiness.
- Require each factory activation to return a non-null fresh actor instance. Detect immediate reuse with reference equality.
- Return initial construction, start, recovery, and cancellation failures through `SpawnAsync`. Do not duplicate them through the failure callback.
- Run `PostStopAsync` for an existing instance after failed startup. Preserve the original startup failure.
- Treat every behaviour exception, including `OperationCanceledException`, as a message failure.
- Discard the failed message. Report the original failure once. Restart unless stop already won the lifecycle gate.
- Run failed-instance `PostStopAsync` before replacement construction. Report cleanup failure separately without blocking replacement.
- Keep the cell, reference, name, mailbox, and pending envelopes across successful restart.
- Create a fresh replacement instance. Restore the initial behaviour before `PreStartAsync` and recovery can change it.
- Permit unlimited repeated successful restarts. Add no delay, backoff, count, window, or public supervision policy.
- Keep the restart decision in one private `ShouldRestart(ActorFailure)` function. Return true for each failed message while the cell accepts messages.
- Stop permanently after replacement construction, start, or recovery failure. Discard pending messages and release the name.
- Let external stop finish an already selected message. Select no later message and discard pending messages.
- Reject an awaited `ActorSystem.StopAsync(Self)` call during active actor work. Use protected `Stop` for self-stop.
- Make external stop idempotent. Cancellation stops only the caller's wait and does not cancel cleanup.
- Stop `Nobody` and stopped local references successfully. Reject null and foreign references.
- Give `PostStopAsync` no cancellation token and no runtime timeout. Cleanup must not wait for actor messages.
- During shutdown, prevent new spawns. Let already reserved spawns finish readiness and return their references before stopping them.
- Stop all owned cells in parallel during disposal. Make repeated disposal idempotent.
- Define `SnapshotActor` as the opt-in snapshot base. Keep `SaveAsync` protected on this type only.
- Require an `IActorStateStore` when spawning a snapshot actor. Fail readiness when no store exists.
- Use the exact actor name as the snapshot storage key. Do not normalise or encode it in the runtime.
- Load after `PreStartAsync` and before normal message selection. Use `SnapshotResult.NotFound` as the only absent result.
- Let the actor validate and apply a found snapshot through `RestoreAsync`. Use `InvalidDataException` for incompatible state.
- Permit `SaveAsync` only during message processing. Require actor code to await one save before starting another.
- Treat a failed or cancelled save as a message failure even when actor code catches the storage exception.
- Give the first failed save precedence over a later behaviour exception from the same message.
- Keep a successful save if later work in the message fails. Restart from the last confirmed snapshot.
- Do not cancel an active save during stop. Wait for the selected message and suppress replacement after stop.
- Define the state-store contract as one current snapshot for each key. Do not add history, metadata, deletion, retries, or serialisation.
- Make `ActorRegistry` a write-once typed role index for selected references. Do not make it an actor inventory.
- Permit any role-key type. Reject duplicate keys, null references, and `ActorRefs.Nobody`.
- Keep stopped references registered. Do not add wait, discovery, removal, replacement, or lifecycle ownership.
- Make `AddHollywood` register one singleton actor system, one singleton registry, and one internal hosted service.
- Let `AddHollywood` work without host-configured actor declarations. Do not spawn actors during service registration.
- Record host-configured actors in declaration order. Start and publish each ready reference in that order.
- Permit each host-configured actor to use registry entries from earlier declarations only. Do not support circular startup dependencies.
- Fail host startup with the original configured-actor failure. Start best-effort actor-system disposal without replacing that failure.
- Stop host-configured actors through actor-system disposal. Host-stop cancellation stops only the host's wait.
- Keep generic actor spawn overloads in `Hollywood`. A directly constructed actor system rejects them and keeps factory spawning available.
- Give Hosting one internal activation delegate through friend-assembly access. Use `ActivatorUtilities.CreateInstance` with the root service provider.
- Retain the actor type and explicit constructor arguments for restart. Require each activation to create a fresh actor.
- Make actors own all DI scopes. Use `PreStartAsync` and `PostStopAsync` for actor-lifetime scopes.
- Use message handling for per-message scopes. The runtime does not create, resolve, own, or dispose a scope.
- Define `ActorFailure` with actor name, actor type, optional message type, and original exception only.
- Use one optional synchronous failure callback. Ignore callback exceptions. Use `Trace.TraceError` when no monitoring logger and no callback exist.

## Monitoring Decisions

### Activation and package boundary

- Give `Hollywood.Monitoring.HollywoodMonitoring` the `SourceName` constant, `WithMonitoring`, and two `AddHollywoodInstrumentation` overloads.
- Set `HollywoodMonitoring.SourceName` to `Hollywood`. Use this name for one process-wide `ActivitySource` and one process-wide `Meter`.
- Use the `Hollywood.Monitoring` package version as the source and meter version. Share both sources across monitored systems.
- Let `WithMonitoring` select one `MonitoringActorCell` factory before system creation. Repeated calls are idempotent. A null target throws `ArgumentNullException`.
- Keep the normal cell as the default. Package installation and OpenTelemetry subscription alone produce no actor signals.
- Give `Hollywood` friend access to `Hollywood.Hosting` and `Hollywood.Monitoring`. Add no reverse friend access.
- Let Hosting supply its root service provider during configuration materialisation. Direct creation supplies no service provider.
- Resolve `ILogger<ActorSystem>` only for Hosting. Use `NullLogger<ActorSystem>` when the logger service is absent. Direct use keeps traces, metrics, callbacks, and trace fallbacks without runtime monitoring logs.
- Let each `AddHollywoodInstrumentation` overload call standard `AddSource` or `AddMeter`. Do not activate runtime monitoring or configure logging, samplers, exporters, collectors, or backends.
- Add no options callback, per-signal switch, actor filter, message filter, root-receive option, lifecycle option, post-creation activation, or dynamic reload.

### Cell and fast-path boundary

- Select one immutable cell factory for each actor system. Every spawn uses that factory.
- Let the local actor reference delegate envelope creation, enqueue, and ask-reply creation to the selected cell.
- Keep all monitoring branches, carriers, sources, and allocations out of the normal cell.
- Let `MonitoringActorCell` reuse the normal state machine through narrow internal operations. Keep monitoring cells, factories, envelopes, carriers, configuration, and signal operations internal.
- Use the normal envelope when no valid context, baggage, or mailbox timing is required. Create monitoring state only for an enabled signal.
- Check duration instruments when an operation starts. Check counters when their event occurs. Check `ILogger.IsEnabled` before structured state creation.
- When no signal needs data, create no monitoring tags, timestamps, activities, measurements, structured log state, or monitoring envelope.

### Trace carrier and activities

- Carry one complete `ActivityContext` and one baggage snapshot with a monitored envelope. Preserve trace identifiers, flags, trace state, and remote-parent state.
- Capture baggage even when no activity exists. Keep baggage separate from activity attributes and log state.
- During valid actor work, use `Activity.Current` first. Otherwise use the invocation's incoming carrier. Outside actor work, use only the caller's current activity.
- Suppress inherited activity, carrier, baggage, and implicit sender after invocation invalidation. Detached work does not extend an actor activity.
- Let `Tell` propagate the effective carrier without a send activity. Do not serialise carriers or use text-map propagation, headers, or activity links.
- Use only Hollywood-owned `hollywood.*` attributes. Do not use development-stage `messaging.*` conventions as a stable contract.
- Let lifecycle code capture only the activity and baggage current at its send call. Do not attach lifecycle work to an actor carrier.
- Use `hollywood.actor.receive` with `ActivityKind.Consumer`. Start it before handler selection and end it after awaited processing and synchronous reporting.
- Create a receive activity only for a valid carried parent. Preserve the effective carrier when sampling returns no activity. Create no root receive activity.
- Give receive activities `hollywood.actor.name`, `hollywood.actor.type`, `hollywood.message.type`, and `hollywood.sender.name`.
- Use `$ask` as the sender name for an ask receive. Use `Type.FullName`, or `Type.Name` when `FullName` is null.
- Restore carried baggage during awaited processing. Restore the prior activity and baggage after processing.
- Keep handled and unhandled receive status `Unset`. Set failed receive status to `Error` with the selected `error.type`.
- Add no status description or exception event. Record no payload, message text, exception message, or stack trace on an activity.
- Keep failure and unhandled reporting inside the receive activity. End the activity before restart or stop work.
- Use `hollywood.actor.ask` with `ActivityKind.Internal`. Start it before enqueue and end it on the first response, cancellation, or response-type failure.
- Give ask activities `hollywood.actor.name`, `hollywood.message.type`, and `hollywood.ask.response.type`. Do not add actor type.
- Let an ask activity start a root trace. Carry its context to the target receive when the SDK creates it.
- Restore the caller's current activity after enqueue while the ask activity remains open internally.
- Create no ask signal for an already-cancelled token. Ignore later responses without telemetry.
- Let an ask to a monitored stopping or stopped local reference create an ask activity and wait for cancellation.
- Let `ActorRefs.Nobody` create no ask activity because it belongs to no actor system.
- Keep successful ask status `Unset`. Set cancellation and wrong-type status to `Error` with the standard exception type.
- Set cancellation `error.type` to `System.OperationCanceledException`. Set wrong-type `error.type` to `System.InvalidCastException`.
- Keep ask and receive outcomes independent. Create no send or lifecycle activity in the first version.

### Metrics

Emit only these metrics:

| Name | Instrument | Unit | Dimensions |
|---|---|---|---|
| `hollywood.actor.message.processed` | `Counter<long>` | `{message}` | `hollywood.actor.type`, `hollywood.message.type` |
| `hollywood.actor.message.failed` | `Counter<long>` | `{message}` | `hollywood.actor.type`, `hollywood.message.type`, `error.type` |
| `hollywood.actor.message.unhandled` | `Counter<long>` | `{message}` | `hollywood.actor.type`, `hollywood.message.type` |
| `hollywood.actor.restart` | `Counter<long>` | `{restart}` | `hollywood.actor.type`, `error.type` |
| `hollywood.actor.message.processing.duration` | `Histogram<double>` | `s` | `hollywood.actor.type`, `hollywood.message.type` |
| `hollywood.actor.message.mailbox.wait.duration` | `Histogram<double>` | `s` | `hollywood.actor.type`, `hollywood.message.type` |

- Use fully qualified type names. Never use actor name, sender, stop reason, failure action, or outcome as a metric dimension.
- Count one processed message after handled, unhandled, or failed terminal processing. Count no envelope discarded before selection.
- Count a failed message even when stop prevents restart. Do not count construction, start, recovery, cleanup, or actor-loop failures as failed messages.
- Measure processing from handler selection through awaited work and synchronous reporting. Use fractional seconds from `Stopwatch`.
- Capture mailbox enqueue time immediately before a successful write. Measure wait until lifecycle-gate selection.
- Treat explicit unhandled reporting as pending. Emit it only after successful handler completion. A later failure replaces it.
- Count a successful restart only after replacement construction, start, and recovery complete. Use the failed actor and exception types.
- Do not emit live-actor, stopped-actor, or mailbox-depth metrics.

### Structured runtime logs

Emit only these runtime records through Hosting:

| Event | Level | Body | Exception |
|---|---|---|---|
| `EventId(1000, "ActorFailure")` | `Error` | `Actor failure.` | Original exception |
| `EventId(1001, "UnhandledMessage")` | `Warning` | `Actor message was unhandled.` | None |

- Give failure records actor name, actor type, optional message type, failure action, and `error.type`.
- Use failure action `restart`, `stop`, or `continue`. Do not revise a record after a later lifecycle race.
- Give unhandled records actor name, actor type, and message type. Use the same fully qualified type-name rule as activities.
- Log every post-readiness failure once. Log a secondary failed-spawn cleanup failure once. Do not log the original spawn failure.
- Write the failure record before the unchanged failure callback. Ignore logger and callback exceptions.
- Use standard provider correlation from `Activity.Current`. Add no custom trace fields.
- Keep `Trace` fallbacks only when monitoring logging is unavailable. Respect logger filters without a trace fallback.
- Never record payloads or call message `ToString()`. Add no sender, baggage, application state, exception message, or stack trace field.
- Attach the original exception to a failure record. Let the application control provider-owned exception redaction.

## Testing Decisions

- Use one framework-neutral behavioural project for all three packages. Use the repository's selected test framework during implementation.
- Use public interfaces for normal behaviour. Use `ActivityListener`, `MeterListener`, and a recording `ILoggerProvider` for in-process signal capture.
- Add one `TracerProvider` smoke check and one `MeterProvider` smoke check for the subscription extensions. Require no exporter or backend.
- Use internal access only for stop-selection, restart-readiness, existing outer-loop failure, and synchronous allocation probes.
- Reuse [Define exact acceptance scenarios](0010-define-exact-acceptance-scenarios.md) for the base runtime.
- Reuse [Define observability acceptance scenarios](0020-define-observability-acceptance-scenarios.md) for monitoring.
- Assert exact activity, metric, and log names. Assert kinds, units, identifiers, bodies, required fields, and allowed dimensions.
- Cover carrier propagation, baggage, sampling omission, receive outcomes, ask settlement, and detached-work invalidation.
- Cover all six metrics, listener timing, discarded envelopes, restart success, and restart failure.
- Cover failure and unhandled records, logger filters, direct-use fallbacks, Hosting parity, and callback ordering.
- Cover package-only, subscription-only, monitored, and dormant-monitoring activation states.
- Use explicit gates and completion sources for lifecycle ordering. Do not use arbitrary delays.
- Warm synchronous probes. Use `GC.GetAllocatedBytesForCurrentThread` on one thread.
- Require zero additional bytes for package-only and dormant fast paths. Do not set a whole-operation allocation budget.
- Run one hostile-data scenario across all signals. Make message `ToString()` throw. Reject payload, baggage, and unapproved fields.
- Pack all three projects before final acceptance. Inspect package metadata, dependencies, assembly references, friend access, namespaces, and public surfaces.
- Require `net10.0` assets and one matching package version. Verify the exact approved dependency graph.
- Test each distinct public guarantee or failure mode once. Do not test an exhaustive equivalent-state cross-product.
- Do not test OpenTelemetry SDK, provider, exporter, collector, or backend behaviour that Hollywood does not own.
- Keep adapter and application snapshot checks from the base runtime acceptance source.

## Out of Scope

- Cluster operation, remoting, discovery, multi-node behaviour, and carrier serialisation.
- Parent and child actors, actor paths, actor selection, and location transparency.
- Routers, stash support, watch, termination messages, timers, dead letters, and scheduler instrumentation.
- Durable mailboxes and guaranteed delivery.
- Configurable supervision, restart policy interfaces, retry limits, delays, and backoff.
- Event sourcing, snapshot history, snapshot deletion, storage provisioning, and built-in storage adapters.
- DynamoDB, AWS, another storage SDK, exporters, collectors, dashboards, and backend-specific configuration.
- A separate `ReceiveActor` class, receive predicates, `ReceiveAny`, runtime `Type` receive overloads, behaviour stacks, and `Unbecome`.
- Public actor context, mailbox, dispatcher, scheduler, resolver, factory, `Props`, monitoring cell, carrier, or system-extension interface.
- Actor name lookup through `ActorSystem`.
- Streaming lifecycle management and an SSE endpoint.
- ASP.NET Core integration beyond standard Hosting abstractions.
- Middleware and health checks.
- Lifecycle and send activities, configurable root receive activities, actor filters, and message filters.
- Actor-name metric dimensions, live-actor metrics, stopped-actor metrics, and mailbox-depth metrics.
- Message payloads and message `ToString()` values in any signal.
- Dynamic monitoring reload, post-creation activation, and Hollywood-owned logging configuration.
- Scope creation or disposal by the actor runtime.
- Repeated `AddHollywood` behaviour and registry rollback after partial host-start failure.
- A general replacement for Akka.NET.

## Further Notes

- The unbounded mailbox can use increasing memory when producers exceed actor throughput. A bounded mailbox requires a later specification.
- Ask cancellation does not cancel actor work. Applications must define protocol messages when they need work cancellation.
- An ask to `Nobody` or a stopped actor can wait without a limit when its token cannot cancel.
- Successful restart has no limit. Review this decision when an application needs configurable supervision.
- A replacement startup or recovery failure permanently stops that actor identity.
- Stored snapshots remain after actor stop and incompatible recovery.
- Storage adapters own key namespacing, encoding, serialisation, atomic replacement, and storage-specific dependencies.
- Actors own DI scopes and snapshot-save sequencing.
- The accepted ADR and Actor runtime architecture define the architectural boundary. This specification defines the implementation and acceptance boundary.
- If project sources conflict, later closed Wayfinder resolution comments take precedence only when they explicitly supersede earlier decisions.
