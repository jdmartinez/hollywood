---
id: WF-0001
title: Specify a minimum local actor runtime
status: closed
labels:
  - wayfinder:map
assignee: jdmartinez
parent:
blocked_by: []
---

## Destination

Resolve all decisions that are necessary before the team writes `SPEC.md`. The specification must define an educational but functional local actor runtime for C# on .NET 10. Keep the accepted MADR accurate when these decisions change its details.

## Notes

- Domain: a single-process local actor runtime that uses the essential semantics of Akka.NET.
- Write all documentation in UK English. Follow [ASD-STE100 Simplified Technical English](https://en.wikipedia.org/wiki/Simplified_Technical_English).
- For each session, use `/grilling` and `/domain-modeling`. Also use `/research` or `/prototype` when the issue label requires it.
- This map produces decisions. Write `SPEC.md` after the map is complete.
- Existing ADR: [Build a minimum local actor runtime](../../docs/adr/0001-build-minimum-local-actor-runtime.md). Update it if a later decision changes its content.
- Architecture guide: [Actor runtime architecture](../../ACTOR_ARCHITECTURE.md). Keep it aligned with each later decision.
- Prefer a small library and native .NET APIs. Add only dependencies that Hosting or DI requires.
- Use a fluent API for Hosting, DI, and similar configuration.
- An actor processes one message at a time. Its mailbox is unbounded and FIFO. `Tell` only adds a message to the mailbox.
- Each `ActorCell` owns one internal `Mailbox` and one asynchronous loop. `Mailbox` wraps `Channel<Envelope>` without exposing its reader or writer.
- An actor has mutable state and an active behaviour. Constructor calls to `Receive<T>` and `ReceiveAsync<T>` register its initial typed handlers. `Become(Action)` replaces the complete handler set. There is no behaviour stack or `Unbecome`.
- `Self` and `Sender` are always valid references. `ActorRefs.Nobody` represents no sender. Do not use `null` for this purpose.
- `Actor` exposes protected `Self`, `Sender`, `Receive`, `ReceiveAsync`, `Become`, `Stop`, and `Unhandled`. Only `SnapshotActor` exposes protected `SaveAsync`. There is no public `ActorContext`.
- One internal, invalidatable `AsyncLocal<ActorInvocation>` carries the active invocation. One-argument `Tell` uses its `Self` during awaited runtime work and uses `Nobody` outside it.
- Each actor has a required and unique name. Name comparison uses `StringComparer.Ordinal` and is case-sensitive. `ActorSystem` has no name.
- `ActorSystem` spawns actors by name. A retained factory must return a fresh actor for each invocation.
- `PreStartAsync(CancellationToken)` runs after construction and before snapshot loading on initial spawn and restart.
- An explicit stop lets the current message finish. It selects no next message. `Actor.Stop` is non-blocking and is valid only during a message.
- `PostStopAsync` has no token or timeout. It must complete and must not wait for actors.
- When an actor throws, the runtime discards the current message and reports the failure. It restarts unless stop already won the lifecycle gate.
- `Ask<T>` receives one response and requires a `CancellationToken`. The runtime has no streaming or SSE behaviour.
- Hosting spawns declared actors in order. Each actor can resolve only registry actors declared earlier.
- `ActivatorUtilities` supports direct singleton and non-disposable transient constructor injection. Actors create and dispose their own scopes.
- Snapshot persistence is optional and storage-independent. The runtime uses the exact actor name as the snapshot key.
- The runtime loads a snapshot after `PreStartAsync` and before the first message. A failed save restarts from the last valid snapshot.

## Decisions so far

- [Research the essential Akka.NET semantics](0002-research-essential-akka-net-semantics.md) — Keep stable cells, serial mailbox processing, sender envelopes, restart identity, one-response Ask, and ordered host start and stop.
- [Define the public runtime contract](0003-define-public-runtime-contract.md) — Use typed receive registration, a small public core contract, one internal invocation context, fresh factory results, and case-sensitive names.
- [Validate the ActorCell state machine](0004-validate-actorcell-state-machine.md) — Use three shared lifecycle states, one mailbox boundary, one stop-selection gate, and one outer loop guard.
- [Define Ask and streaming interoperability](0005-define-ask-and-streaming.md) — Require a cancellation token for one-response Ask and treat streams as ordinary response objects.
- [Define explicit snapshot persistence](0006-define-explicit-snapshot-persistence.md) — Use immutable snapshots, exact actor-name keys, message-only saves, and actor-owned restore logic.
- [Define Hosting, DI, and ActorRegistry](0007-define-hosting-di-and-actorregistry.md) — Add ordered host spawning, earlier-declaration registry access, actor-owned scopes, and ready-to-use spawning.
- [Define failures, observability, and restart extension](0008-define-failures-observability-and-restart-extension.md) — Use unlimited successful restarts, permanent stop after replacement or unexpected loop failure, and one failure callback.
- [Decide packages and dependencies](0009-decide-packages-and-dependencies.md) — Split `Hollywood` from `Hollywood.Hosting`, keep core dependency-free, and isolate one Hosting abstractions dependency.
- [Define exact acceptance scenarios](0010-define-exact-acceptance-scenarios.md) — Require public behavioural checks, deterministic internal lifecycle checks, and inspection of packed package artefacts.
- [Align the accepted ADR with final decisions](0011-align-the-accepted-adr-with-final-decisions.md) — Record completion of ADR alignment. Keep `SPEC.md` as the next deliverable.
- [Implement a minimum local actor runtime](0012-implement-minimum-local-actor-runtime.md) — Publish the final specification with the `ready-for-agent` label.

## Next deliverable

Implement [Implement a minimum local actor runtime](0012-implement-minimum-local-actor-runtime.md).

## Out of scope

- Cluster, remoting, discovery, and multi-node operation.
- Parent and child actors, paths, selection, configurable supervision, and actor location.
- Routers, stash, watch, termination messages, timers, durable mailboxes, and guaranteed delivery.
- Event sourcing and storage provisioning.
- In-memory buffering or retry for snapshots during a state-store outage.
- DynamoDB or another storage SDK in the package.
- A separate `ReceiveActor` class, receive predicates, `ReceiveAny`, runtime `Type` receive overloads, boolean-returning handlers, stacked behaviours, and `Unbecome`.
- Middleware, health checks, and advanced ASP.NET Core configuration.
- OpenTelemetry integration, activities, metrics, and trace-context propagation.

## Resolution comments

The decision map is complete. `SPEC.md` contains the final implementation and acceptance boundary. [Implement a minimum local actor runtime](0012-implement-minimum-local-actor-runtime.md) publishes the same specification for implementation.

The project owner later replaced manual `ReceiveAsync(object)` dispatch with the simplified typed registration contract in [Define the public runtime contract](0003-define-public-runtime-contract.md). This amendment includes `Receive<T>`, `ReceiveAsync<T>`, and `Become(Action)`. It keeps the additional Akka.NET receive functions out of scope.
