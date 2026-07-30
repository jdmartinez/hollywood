---
id: WF-0010
title: Define exact acceptance scenarios
status: closed
labels:
  - wayfinder:grilling
assignee: jdmartinez
parent: "[Specify a minimum local actor runtime](0001-specify-minimum-local-actor-runtime.md)"
blocked_by:
  - "[Decide packages and dependencies](0009-decide-packages-and-dependencies.md)"
---

## Question

Which exact behavioural and package checks must the implementation pass before it satisfies the specification? Define the minimum acceptance scenarios for actor identity, messaging, Ask, lifecycle races, restart, snapshots, Hosting, DI, package boundaries, and dependency constraints. Keep the suite observable through public APIs unless a lifecycle rule requires internal access.

## Resolution comments

The acceptance suite must cover each explicit rule that changes caller-visible behaviour. One scenario can check several rules when they use the same setup. Use public APIs except for the deterministic stop-versus-selection race and outer-loop failure injection. Give the test assembly internal access through `InternalsVisibleTo`.

Do not fix a test framework, unspecified exception types, or exact log templates. Assert log severity and required content. Do not require a real SSE endpoint. `Ask<IAsyncEnumerable<T>>` and `Ask<ChannelReader<T>>` provide the complete stream-interoperability check.

The package does not implement an `IActorStateStore` adapter. Record atomic replacement, post-commit cancellation, serialisation, and cross-key concurrency as adapter conformance requirements in `SPEC.md`. Record snapshot immutability, actor-owned save sequencing, and the `PostStopAsync` no-actor-wait rule as application conformance requirements. Runtime tests must use controllable stores and scopes.

### Actor identity and spawning

1. Reject null, empty, whitespace-only, padded, and `$nobody` names before factory execution.
2. Accept a name that contains internal whitespace, punctuation, and non-ASCII text.
3. Reserve `Counter` and block its factory. Concurrently spawn `counter`. Let both spawns complete with different references. Preserve each exact name.
4. While `Counter` is reserved, reject another `Counter` with `InvalidOperationException`. Do not execute the duplicate factory. Use `StringComparer.Ordinal` for name ownership.
5. Stop `Counter`, then spawn `Counter` again. Require a new reference. Keep the old reference stopped. Sending to or stopping the old reference must not affect the new actor.
6. Make factory failure, initial `PreStartAsync` failure, initial recovery failure, a null factory result, and spawn cancellation discard queued messages and release the name. Run `PostStopAsync` when an instance exists. Return the original factory, hook, or recovery exception. Use `InvalidOperationException` for a null result.
7. Retain one factory across restart. Require every invocation to return a fresh actor. Return the first actor again and detect reuse with `ReferenceEquals`. Report `InvalidOperationException`, stop permanently, discard pending messages, and release the name.
8. Keep `ActorRefs.Nobody` as one singleton named `$nobody`. It must discard valid messages.

### Invocation context, messaging, and behaviour

1. Register one synchronous handler with `Receive<T>`. Send `T` and invoke that handler once.
2. Register one asynchronous handler with `ReceiveAsync<T>`. Block it and confirm that `Tell` returns without waiting. Confirm FIFO delivery and no overlapping handler calls.
3. Define `ConcreteMessage` as a subclass of `BaseMessage` and an implementation of `IMessage`. Register `ReceiveAsync<IMessage>`, `Receive<BaseMessage>`, then `Receive<ConcreteMessage>`. Send `ConcreteMessage` and require only the interface handler. Reverse the registration order in another actor and require only the concrete handler.
4. Parameterise duplicate registration with these pairs for one `T`: `Receive` then `Receive`, `Receive` then `ReceiveAsync`, `ReceiveAsync` then `Receive`, and `ReceiveAsync` then `ReceiveAsync`. Require `InvalidOperationException` for the second registration.
5. Register a specific handler followed by `Receive<object>` or `ReceiveAsync<object>`. Accept both registrations. Parameterise each object handler, then attempt another registration. Require `InvalidOperationException` for the later registration.
6. Replace one behaviour through `Become`. Register a type that the previous behaviour used and accept it. Register a handler after the previous behaviour's object handler and accept it. Confirm that duplicate and object-handler finality validation applies only inside one handler set.
7. Reject null handlers with `ArgumentNullException`. Call a receive-registration method outside construction or a `Become` configuration action. Require `InvalidOperationException`.
8. Send a message with no compatible handler. Call `Unhandled` automatically. Write one warning and continue processing later messages.
9. Send concurrently from two senders. Preserve each sender's order. Do not require one total order between senders.
10. Confirm the explicit envelope sender. Confirm that one-argument `Tell` uses the current `Self` during awaited runtime work. `Sender` must equal the envelope sender during message handling and `Nobody` at all other times.
11. Start detached work during runtime work. Let the runtime work finish. Confirm that a later one-argument `Tell` from the detached work uses `Nobody`.
12. Call `Become`, `Stop`, and `SaveAsync` from detached work after invocation invalidation. Require `InvalidOperationException` for each applicable operation.
13. Confirm that one internal, invalidatable `AsyncLocal<ActorInvocation>` supplies the active invocation. Confirm that no public `ActorContext` exists.
14. Call `Become(Action)` during construction, `PreStartAsync`, restore, and message handling. Configure a complete replacement handler set. Use it for the next message after startup or the current message completes. Confirm that handlers from the replaced set no longer run.
15. Call `Become` during `PostStopAsync`. Require no effect and complete cleanup.
16. Reject null messages and null explicit senders before queueing work. Reject a null `Become` configuration action during behaviour configuration.
17. Send through `Self` during construction, `PreStartAsync`, or recovery. Queue the message immediately. Do not process it before startup completes.

### `Ask<T>`

1. Require a `CancellationToken` argument. Confirm that the method has no optional token, timeout parameter, or default timeout.
2. Return the first response assignable to `T`. Discard every later response.
3. Fault with `InvalidCastException` when the first response is not assignable to `T`. Discard later responses.
4. Use an already-cancelled token. Return a cancelled task and do not queue the request.
5. Cancel after queueing. Cancel only the caller's wait. Continue actor work and discard a later response.
6. Run response-first and cancellation-first races. The first terminal event must win.
7. Ask a stopping actor, a stopped actor, and `Nobody`. The ask must not complete before caller cancellation.
8. Fail and restart the target without a response. The ask must remain incomplete until cancellation.
9. Return `IAsyncEnumerable<T>` and `ChannelReader<T>` objects unchanged by reference. Confirm that the runtime does not enumerate, buffer, cancel, complete, or dispose them.
10. Reject a null request without queueing it.
11. Use `CancellationTokenSource.CancelAfter`. Require task cancellation, not `TimeoutException`.
12. Run two concurrent asks. Confirm that each uses an isolated reply reference and receives only its own first response.
13. Interleave `Tell` and `Ask<T>` calls. Confirm that asks have the same FIFO mailbox priority as tells.

### Startup and restart hooks

1. On initial spawn, require this order: construction, `PreStartAsync`, snapshot load, optional restore, then message selection.
2. On restart, require this order: failed-instance `PostStopAsync`, fresh construction, `PreStartAsync`, snapshot load, optional restore, then message selection.
3. Fail initial `PreStartAsync`. Run `PostStopAsync`, propagate the original exception without a wrapper, discard queued messages, and release the name. Do not send the original exception to `onFailure`.
4. Also fail `PostStopAsync` during initial-failure cleanup. Preserve the `PreStartAsync` exception and report the cleanup exception once.
5. Fail restart `PreStartAsync`. Report it once, run replacement `PostStopAsync`, stop permanently, discard pending messages, and release the name.

### Lifecycle

1. Call protected `Actor.Stop()` during a message. Confirm that it returns without waiting. Finish the current message, select no next message, and discard pending and later messages.
2. Call protected `Actor.Stop()` during construction, `PreStartAsync`, or restore. Require `InvalidOperationException`. Call it during `PostStopAsync`. Require no effect.
3. Stop an actor externally with one selected message and pending messages. Finish the selected message. Discard pending and later messages.
4. Use the internal test seam to control the cell gate. When selection wins, finish that message. When stop wins, select no new message.
5. Call `ActorSystem.StopAsync(Self)` from active actor work. Require `InvalidOperationException` without starting a stop wait.
6. Stop during failed-instance cleanup. Finish cleanup and do not construct a replacement.
7. Stop during replacement `PreStartAsync`, load, or restore. Cancel the active operation, wait for its return, and process no messages with the replacement.
8. Start shutdown after a spawn reserves its name. Complete the spawn's construction and recovery. Require `SpawnAsync` to return its reference. Then require shutdown to stop that actor and release its name.
9. Reject a spawn that has not reserved a name when shutdown begins with `ObjectDisposedException`. Keep repeated disposal idempotent.
10. Cancel a `StopAsync` wait. Continue cleanup and name release.
11. Make `StopAsync` complete for `Nobody` and a stopped local reference. Require `ArgumentNullException` for null and `ArgumentException` for a foreign reference.
12. Confirm that `PostStopAsync` has no token or timeout. Delay its completion and confirm that the runtime waits without a runtime timeout. Report a hook failure and continue cleanup.

### Restart and runtime failure containment

1. Parameterise `Receive<T>` and `ReceiveAsync<T>` handlers. Throw a normal exception and `OperationCanceledException` from each handler form. Discard each failed message and report its original exception once.
2. Keep pending messages, their FIFO order, the actor reference, and the name across a successful restart. Never retry the failed message.
3. Complete failed-instance `PostStopAsync` before replacement construction.
4. Start the replacement with fresh mutable state and the handler set registered by its constructor, subject to changes in `PreStartAsync` and restore.
5. Cause three consecutive message failures. Require three successful replacements and later message processing. Confirm that the public API has no retry count, delay, backoff, time window, or policy configuration. Do not use timing assertions.
6. Fail replacement construction. Report that failure once in addition to the failed-message report. Stop permanently, discard pending messages, and release the name.
7. Fail replacement recovery. Report that failure once in addition to the failed-message report. Run replacement cleanup, stop permanently, keep the snapshot, and release the name.
8. Fail `PostStopAsync` during restart. Report it separately and continue replacement.
9. Throw from `onFailure`. Keep processing, restart, stop, spawn, cleanup, and shutdown unchanged.
10. Inspect each `ActorFailure`. Confirm the exact actor name, actor type, optional message type, and original exception. Use a null message type for construction, `PreStartAsync`, recovery, cleanup, and unexpected runtime failures.
11. Inject an unexpected exception outside actor code into the outer `ActorCell` loop. Report it once, stop permanently, discard pending messages, and release the name. Do not restart the loop.

### Snapshots

1. Spawn a `SnapshotActor` without a store. Fail with `InvalidOperationException`, discard queued messages, and release the name.
2. Return `SnapshotResult.NotFound`. Keep state and behaviour from construction and `PreStartAsync`.
3. Return `SnapshotResult.Found`. Complete `RestoreAsync` before message processing. Apply a behaviour selected by `Become` during restore.
4. Spawn `Counter` and `counter`. Pass each exact name to the store as a distinct key. Preserve each name on its actor reference.
5. Save successfully, then fail later in the same message. Restart from the new snapshot.
6. Fail or cancel a save, including when actor code catches the store exception. Fail the message and restart from the last confirmed snapshot.
7. Follow a failed save with a behaviour exception. Report only the first save failure. Do not create `AggregateException`.
8. Make an active save fail after stop starts. Confirm that stop does not cancel its token. Wait for the message. Report the save failure without creating a replacement.
9. Reject a null save and a null load result. Make `new SnapshotResult.Found(null)` throw `ArgumentNullException`. Keep `SnapshotResult.NotFound` as the only absent value.
10. Reject an incompatible snapshot with `InvalidDataException`. Fail initial spawn or stop a replacement permanently. Do not delete the snapshot.
11. Call `SaveAsync` during construction, `PreStartAsync`, restore, or `PostStopAsync`. Require `InvalidOperationException`.
12. Call and await `SaveAsync` during message handling. Permit the operation.
13. Call `SaveAsync` from invalidated detached work. Require `InvalidOperationException`.
14. Stop during load or restore. Cancel that work, wait for its return, and process no messages.

### Hosting and DI

1. Call `AddHollywood`. Resolve one singleton `ActorSystem`, one singleton `ActorRegistry`, and one internal singleton `IHostedService`. Spawn no actors during service registration.
2. Call `AddHollywood()` without actor declarations. Start successfully and support generic dynamic spawning.
3. Configure multiple actors. Spawn them in declaration order. Complete construction, `PreStartAsync`, and recovery before each registry publication. Complete host start only after all configured actors are ready.
4. Let a configured actor resolve a registry actor declared earlier. Require the exact reference. Let an earlier actor request a later registry actor during `PreStartAsync`. Fail startup. Do not support circular startup dependencies.
5. Parameterise construction, `PreStartAsync`, recovery, cancellation, duplicate-name, and duplicate-key start failures. Preserve the original exception. Confirm that best-effort actor-system disposal starts and that a cleanup failure does not replace the original exception.
6. Stop the host with active and pending messages. Request actor stops in parallel, finish active messages, discard pending messages, and wait for all actors.
7. Cancel the host-stop token. Stop only the host's wait. Continue actor-system disposal and actor cleanup.
8. Activate an unregistered actor through `ActivatorUtilities.CreateInstance`. Resolve a direct singleton and a direct non-disposable transient constructor dependency. Resolve explicit arguments from the provided `object?[]`. Reuse the actor type and explicit arguments after restart, but create a fresh actor.
9. Call each generic spawn overload on a directly constructed system. Require `InvalidOperationException`. Keep factory spawning available.
10. Use an actor-lifetime scope. Create and resolve it in `PreStartAsync`. Dispose it in `PostStopAsync` after explicit stop, shutdown, failed recovery, and restart.
11. Use a per-operation scope. Create, resolve, and dispose it in a registered asynchronous handler for each message.
12. Confirm through a controllable scope factory that the runtime never creates, resolves, owns, or disposes a scope.
13. Register an optional `IActorStateStore`. Confirm that the Hosting-created actor system uses it.

Repeated `AddHollywood` calls and registry state after a partial start failure have no acceptance rule. No prior decision defines those behaviours.

### `ActorRegistry`

1. Register a reference under an unconstrained role-key type. Return the same reference through `Get<TKey>`.
2. Confirm that `AddActor<TActor>` uses `TActor` as its key. Confirm that `AddActor<TActor,TKey>` uses `TKey`.
3. Reject duplicate keys, null references, and `ActorRefs.Nobody`.
4. For a missing key, make `Get<TKey>` throw `KeyNotFoundException`. Make `TryGet<TKey>` return false and output `ActorRefs.Nobody`.
5. Stop a registered actor. Keep the stopped reference registered without removal or replacement.
6. Confirm that the public API has no wait, discovery, removal, replacement, or lifecycle-ownership operation. It must not contain `IRequiredActor<TKey>`.

### Observability

1. Return initial construction, `PreStartAsync`, and recovery failures through `SpawnAsync`. Do not call `onFailure` for them.
2. Fail `PostStopAsync` during failed-spawn cleanup. Preserve the spawn exception and report the cleanup exception separately with a null message type.
3. Omit `onFailure`. Write one `Trace.TraceError` entry for each later reportable failure.
4. Supply `onFailure`. Use it instead of the default error trace.
5. Call `Unhandled`. Write one `Trace.TraceWarning` entry with actor name, actor type, and message type. Exclude payload and sender. Do not restart or call `onFailure`.
6. Confirm that public `ActorFailure` data consists only of `ActorName`, `ActorType`, `MessageType`, and `Exception`.
7. Block `onFailure`. Confirm that failure handling does not continue until the callback returns.
8. Attach activity and meter listeners. Process a message while its sender has an active trace context. Confirm that the runtime emits no activity or metric and does not propagate the sender trace context.

### Packed artefacts and public surface

Run the package checks against packed `.nupkg` artefacts, not only project files.

1. Confirm packages named `Hollywood` and `Hollywood.Hosting`. Both must contain `net10.0` assets and use the same package version. Their public namespaces must match their package names.
2. Confirm that `Hollywood` owns `Actor`, `IActorRef`, `ActorRefs`, `ActorSystem`, `ActorFailure`, `ActorRegistry`, `SnapshotActor`, `SnapshotResult`, and `IActorStateStore`. Do not expose cells, envelopes, mailboxes, concrete actor-reference types, `ActorInvocation`, or `ActorContext`.
3. Confirm protected `Self`, `Sender`, `Receive<T>(Action<T>)`, `ReceiveAsync<T>(Func<T, ValueTask>)`, `Become(Action)`, `Stop`, and `Unhandled(object)` on `Actor`. Confirm protected `SaveAsync` only on `SnapshotActor`. Confirm `PreStartAsync(CancellationToken)` and parameterless `PostStopAsync` on `Actor`. Confirm that no abstract `ReceiveAsync(object)` method exists.
4. Confirm factory spawning and these exact generic overloads on `ActorSystem`: `(string name, CancellationToken cancellationToken = default)` and `(string name, object?[] arguments, CancellationToken cancellationToken = default)`.
5. Confirm that `IActorRef.Ask<T>` requires a non-optional `CancellationToken`. Confirm that one-argument and explicit-sender `Tell` remain available.
6. Confirm that `Hollywood` NuGet dependency groups contain no dependencies; an empty group is valid. The assembly must not reference Hosting, DI, ASP.NET Core, OpenTelemetry, or a storage SDK.
7. Confirm that the `Hollywood.Hosting` public surface contains only `HollywoodHostingExtensions` and `ActorRuntimeBuilder`, with the exact members selected in [Decide packages and dependencies](0009-decide-packages-and-dependencies.md). Keep the hosted service and configured-actor declarations internal.
8. Confirm that `Hollywood.Hosting` depends on the exact packed version of `Hollywood`. Its only direct external package dependency must be `Microsoft.Extensions.Hosting.Abstractions` version `10.0.0`.
9. Confirm that `Hollywood.Hosting` has no direct package reference other than `Hollywood` and `Microsoft.Extensions.Hosting.Abstractions`. It must have no `Microsoft.AspNetCore.App` framework reference.
10. Confirm that neither package has a direct dependency on ASP.NET Core, OpenTelemetry, AWS, another storage SDK, or another unapproved package. Permit transitive DI and logging abstractions from `Microsoft.Extensions.Hosting.Abstractions`.
11. Confirm `InternalsVisibleTo("Hollywood.Hosting")` for activation. Allow one additional test-assembly grant for deterministic lifecycle and loop-guard tests.
12. Confirm that the public surface has no separate `ReceiveActor`, receive predicate, `ReceiveAny`, runtime `Type` receive overload, boolean-returning receive handler, behaviour stack, `Unbecome`, resolver, actor-factory interface, `Props`, system-extension mechanism, supervision policy, failure counter, timeout parameter, streaming lifecycle API, name-based actor lookup, public mailbox API, or public actor context.

These checks define the minimum acceptance boundary. Implementation tests can split or parameterise them without changing their required observations.
