---
status: accepted
date: 2026-07-24
updated: 2026-07-30
decision-makers:
  - Project owner
consulted:
  - Akka.NET official documentation and source code
  - OpenTelemetry official documentation and semantic conventions
informed: []
---

# Build a minimum local actor runtime

Build a local actor runtime for C# on .NET 10. Keep core, Hosting, and optional monitoring in three packages. Preserve a dependency-free normal runtime path.

## Context

The application needs local actors with stable identity, serial message processing, restart, explicit snapshots, and Hosting integration.

Akka.NET supplies these functions with distributed and advanced functions that this project does not need. Separate service implementations would repeat mailbox, lifecycle, cancellation, and shutdown logic.

Operators also need local traces, metrics, and correlated failure records. Applications must retain control of OpenTelemetry sampling, logging, export, and backend policy.

## Decision

Publish three `net10.0` packages with one matching version:

- `Hollywood` contains the runtime, shared configuration, registry, and snapshot contracts.
- `Hollywood.Hosting` contains dependency injection (DI), ordered host start, registry publication, and host shutdown.
- `Hollywood.Monitoring` contains optional OpenTelemetry-compatible actor instrumentation.

### Core runtime

Each actor identity has one stable cell, reference, name, mailbox, and retained factory. A restart replaces only the actor instance.

One asynchronous cell loop owns construction, recovery, message processing, restart, and cleanup. One lifecycle gate orders stop against selection of the next envelope.

Actors register typed handlers. The first compatible handler in registration order handles a message. The runtime calls `Unhandled` when no handler matches.

Every `Ask<T>` requires a cancellation token. The first response, cancellation, or wrong response type settles the ask.

Snapshot persistence is explicit and storage-independent. The exact actor name is the snapshot key. Application adapters own serialisation and storage dependencies.

A write-once `ActorRegistry` publishes selected references by role key. Hosting starts configured actors in declaration order.

### Shared configuration

`HollywoodConfigurationBuilder` is the one configuration interface for direct and Hosting use. It owns state-store, failure-handler, actor-declaration, and cell-selection configuration.

`ActorSystem.Create` runs its callback before system creation. `AddHollywood` runs its callback before service registration. A callback failure propagates unchanged and leaves no system or partial registration.

The builder constructor is internal. It has no public `Build` operation. Runtime materialisation freezes one immutable configuration.

### Monitoring activation

Package installation alone changes no runtime behaviour. OpenTelemetry source subscription alone also changes no actor behaviour.

`WithMonitoring` selects `MonitoringActorCell` before system creation. It has no callback, options, filters, reload, or post-creation activation. Repeated calls are idempotent.

The normal `ActorCell` contains no monitoring branch, carrier, or allocation. The local actor reference delegates send-entry operations to the selected cell.

`MonitoringActorCell` reuses the normal state machine. It owns its envelope, carrier, sources, logger integration, and signal boundaries.

`Hollywood` grants friend access to `Hollywood.Hosting` and `Hollywood.Monitoring`. No reverse friend access exists.

### Trace and metric sources

Use `Hollywood` as the process-wide `ActivitySource` and `Meter` name. Use the `Hollywood.Monitoring` package version as the source version.

`AddHollywoodInstrumentation` has trace-provider and meter-provider overloads. They subscribe standard OpenTelemetry builders. They do not activate monitoring or configure logging and exporters.

Applications configure OpenTelemetry Logging through standard logging extensions.

### Trace contract

Propagate `ActivityContext` and baggage through local monitored envelopes. Preserve trace identifiers, flags, trace state, and remote-parent state.

Use `hollywood.actor.receive` with `ActivityKind.Consumer`. Require a valid incoming context. Create no root receive activity.

Use `hollywood.actor.ask` with `ActivityKind.Internal`. Permit a root ask activity. End it on the first response, cancellation, or wrong response type.

Create no send, restart, stop, or other lifecycle activity.

Use only Hollywood-owned `hollywood.*` attributes. Do not present development-stage OpenTelemetry messaging conventions as a stable contract.

### Metric contract

Emit only these instruments:

| Name | Instrument | Unit |
|---|---|---|
| `hollywood.actor.message.processed` | `Counter<long>` | `{message}` |
| `hollywood.actor.message.failed` | `Counter<long>` | `{message}` |
| `hollywood.actor.message.unhandled` | `Counter<long>` | `{message}` |
| `hollywood.actor.restart` | `Counter<long>` | `{restart}` |
| `hollywood.actor.message.processing.duration` | `Histogram<double>` | `s` |
| `hollywood.actor.message.mailbox.wait.duration` | `Histogram<double>` | `s` |

Metric dimensions use actor type, message type, and `error.type` only where specified. Actor names never become metric dimensions.

Count restart only after replacement construction, start, and recovery succeed. Discarded envelopes emit no message measurement.

### Runtime log contract

Hosting emits two fixed runtime records through `ILogger<ActorSystem>`:

- `EventId(1000, "ActorFailure")`, `Error`, body `Actor failure.`, with the original exception.
- `EventId(1001, "UnhandledMessage")`, `Warning`, body `Actor message was unhandled.`, without an exception.

Write a failure record before the unchanged failure callback. Keep message-failure reporting inside the active receive activity.

Direct systems emit no monitoring runtime logs. They retain the failure callback and normal `Trace` fallbacks.

### Privacy and fast paths

Never record message payloads. Never call message `ToString()` for observability.

Keep baggage as propagation data. Use actor and sender names only in approved trace and log fields. Add no custom trace identifiers to logs.

When no signal needs data, create no monitoring tags, timestamps, activities, measurements, structured log state, or monitoring envelope.

### Package dependencies

`Hollywood` has no `PackageReference`.

`Hollywood.Hosting` depends on:

- The exact matching `Hollywood` version.
- `Microsoft.Extensions.Hosting.Abstractions` version `10.0.0`.

`Hollywood.Monitoring` depends on:

- The exact matching `Hollywood` version.
- `OpenTelemetry` version `1.17.0`.
- `Microsoft.Extensions.Logging.Abstractions` version `10.0.0`.

`Hollywood.Monitoring` does not depend on `Hollywood.Hosting`. No package depends on ASP.NET Core, a storage software development kit, or an exporter.

## Consequences

- The core runtime remains small and free of package dependencies.
- Package installation does not add monitoring work to normal systems.
- Monitoring can observe send and receive boundaries without branches in the normal cell.
- Applications retain standard OpenTelemetry and logging policy.
- The project owns actor lifecycle and signal correctness.
- The unbounded mailbox can use increasing memory under producer pressure.
- Direct systems do not receive runtime monitoring logs.
- The first version has no remote propagation, lifecycle activities, filters, or mailbox-depth measurement.

## Considered options

### Use Akka.NET and Akka.Hosting

This option provides a mature runtime and ecosystem. It also adds distributed functions, dependencies, concepts, and configuration that this project does not need.

### Add monitoring branches to the normal cell

This option reduces type substitution. It also adds checks and possible allocations to every normal actor operation. The project rejected it.

### Use an optional monitoring cell

This option preserves one state machine and a clean normal fast path. The project accepted it.

## Confirmation

[Define exact acceptance scenarios](../../.wayfinder/issues/0010-define-exact-acceptance-scenarios.md) defines core runtime acceptance.

[Define observability acceptance scenarios](../../.wayfinder/issues/0020-define-observability-acceptance-scenarios.md) defines monitoring acceptance.

The monitoring suite checks signals, propagation, lifecycle races, privacy, dormant allocations, package artefacts, dependencies, public interfaces, and friend access.

See [Actor runtime architecture](../../ACTOR_ARCHITECTURE.md), [Actor runtime project structure](../../ACTOR_STRUCTURE.md), and [Domain glossary](../../CONTEXT.md).
