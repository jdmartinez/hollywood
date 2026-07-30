# Actor runtime project structure

## Document status

This document defines the minimum repository structure for the local actor runtime and its optional monitoring package.

The package boundaries, dependencies, public interfaces, and acceptance sources are final.

## Structure rules

- Keep the public runtime and shared configuration in `Hollywood`.
- Keep lifecycle and concurrency work internal.
- Keep Hosting integration in `Hollywood.Hosting`.
- Keep all actor instrumentation in `Hollywood.Monitoring`.
- Keep the normal actor cell free from monitoring branches and allocations.
- Use one behavioural test project for all three packages.
- Keep storage adapters, exporters, collectors, and dashboards outside the runtime.
- Do not copy prototype code into production code.

## Recommended tree

```text
.
├── Hollywood.slnx
├── SPEC.md
├── ACTOR_ARCHITECTURE.md
├── ACTOR_STRUCTURE.md
├── CONTEXT.md
├── global.json
├── Directory.Build.props
│
├── src/
│   ├── Hollywood/
│   │   ├── Hollywood.csproj
│   │   ├── Actor.cs
│   │   ├── ActorReferences.cs
│   │   ├── ActorRegistry.cs
│   │   ├── ActorSystem.cs
│   │   ├── HollywoodConfigurationBuilder.cs
│   │   ├── Snapshots.cs
│   │   └── Internal/
│   │       ├── ActorCell.cs
│   │       └── Mailbox.cs
│   │
│   ├── Hollywood.Hosting/
│   │   ├── Hollywood.Hosting.csproj
│   │   ├── HollywoodHostingExtensions.cs
│   │   └── ActorRuntimeHostedService.cs
│   │
│   └── Hollywood.Monitoring/
│       ├── Hollywood.Monitoring.csproj
│       ├── HollywoodMonitoring.cs
│       └── Internal/
│           └── MonitoringActorCell.cs
│
├── tests/
│   └── Hollywood.Tests/
│       ├── Hollywood.Tests.csproj
│       ├── ActorSystemTests.cs
│       ├── MessagingTests.cs
│       ├── LifecycleTests.cs
│       ├── SnapshotTests.cs
│       ├── ActorRegistryTests.cs
│       ├── HostingTests.cs
│       ├── MonitoringTests.cs
│       └── TestSupport.cs
│
├── docs/
│   ├── adr/
│   │   └── 0001-build-minimum-local-actor-runtime.md
│   ├── research/
│   └── prototypes/
│       ├── actorcell-state-machine/
│       └── monitoring-actorcell-substitution/
│
└── .wayfinder/
    ├── README.md
    └── issues/
```

This tree fixes ownership. It does not require one file for each signal or internal helper.

## Core responsibilities

### `Actor.cs`

Keep these public actor functions together:

- `Actor`.
- Protected `Self` and `Sender`.
- Typed `Receive<T>` and `ReceiveAsync<T>` registration.
- `Become`, `Stop`, and `Unhandled`.
- `PreStartAsync` and `PostStopAsync`.

Keep invocation context internal. Add no monitoring API to `Actor`, `Self`, or `ActorInvocation`.

### `ActorReferences.cs`

Keep `IActorRef`, `ActorRefs.Nobody`, local references, and ask reply references together.

The local reference delegates envelope creation, enqueue, and ask-reply creation to its selected cell. This delegation is the send-entry seam.

### `ActorSystem.cs`

Keep these functions together:

- `ActorFailure`.
- `ActorSystem.Create`.
- Actor spawn and stop.
- Cell ownership and name release.
- Failure callbacks and normal `Trace` fallbacks.
- Runtime disposal.

Keep the `ActorSystem` constructor internal. Keep direct factory spawn available. Keep generic dependency injection (DI) activation behind an internal delegate.

### `HollywoodConfigurationBuilder.cs`

Own the shared configuration interface:

```csharp
public sealed class HollywoodConfigurationBuilder
{
    internal HollywoodConfigurationBuilder();

    public HollywoodConfigurationBuilder WithStateStore(
        IActorStateStore stateStore);

    public HollywoodConfigurationBuilder WithFailureHandler(
        Action<ActorFailure> handler);
}
```

The builder has no public `Build` operation. `ActorSystem.Create` freezes its immutable configuration.

Keep this cell-selection seam internal:

```csharp
internal void SetActorCellFactory(
    Func<IServiceProvider?, ActorCellFactory> factory);
```

`Hollywood` owns `ActorCellFactory` and the normal factory. Do not expose either type.

### `Snapshots.cs`

Keep `SnapshotActor`, `SnapshotResult`, and `IActorStateStore` together.

Do not add serialisation, retries, storage models, or storage dependencies.

### `Internal/ActorCell.cs`

This file owns the deep runtime state machine:

- One actor identity and mailbox.
- The current actor instance and sender.
- The invalidatable invocation.
- Construction, recovery, processing, restart, and cleanup.
- Stop and message-selection ordering.
- Narrow operations that `MonitoringActorCell` can override.
- The private `ShouldRestart` decision.

The normal cell contains no monitoring condition, carrier, timestamp, activity, metric, log state, or monitoring allocation.

### `Internal/Mailbox.cs`

Keep the narrow mailbox and normal envelope together. The mailbox wraps one unbounded `Channel<Envelope>`.

Expose only enqueue, wait, take, complete, and discard operations to the cell.

## Hosting responsibilities

### `HollywoodHostingExtensions.cs`

Contain these public extensions:

```csharp
public static IServiceCollection AddHollywood(
    this IServiceCollection services,
    Action<HollywoodConfigurationBuilder>? configure = null);

public static HollywoodConfigurationBuilder AddActor<TActor>(
    this HollywoodConfigurationBuilder configuration,
    string name)
    where TActor : Actor;

public static HollywoodConfigurationBuilder AddActor<TActor, TKey>(
    this HollywoodConfigurationBuilder configuration,
    string name)
    where TActor : Actor;
```

Run the callback before service registration. A callback failure adds no partial registrations.

Record actor declarations in order. Do not create actors during service registration.

### `ActorRuntimeHostedService.cs`

Keep ordered host start, registry publication, failed-start cleanup, and host shutdown in this internal type.

Use the root `IServiceProvider` for DI activation and monitoring materialisation. Do not make the application call runtime start or shutdown helpers.

## Monitoring responsibilities

### `HollywoodMonitoring.cs`

Contain the complete public monitoring interface:

```csharp
public static class HollywoodMonitoring
{
    public const string SourceName = "Hollywood";

    public static HollywoodConfigurationBuilder WithMonitoring(
        this HollywoodConfigurationBuilder configuration);

    public static TracerProviderBuilder AddHollywoodInstrumentation(
        this TracerProviderBuilder builder);

    public static MeterProviderBuilder AddHollywoodInstrumentation(
        this MeterProviderBuilder builder);
}
```

`WithMonitoring` selects the monitoring cell before system creation. It has no callback or options. Repeated calls are idempotent.

The OpenTelemetry extensions subscribe to the `Hollywood` source and meter only. They do not activate monitoring or configure logging and exporters.

This source group can also own the process-wide `ActivitySource`, `Meter`, instrument declarations, and fixed log definitions. Do not split them unless the implementation becomes difficult to navigate.

### `Internal/MonitoringActorCell.cs`

Own these internal functions:

- Monitoring cell substitution.
- Monitoring envelopes and trace carriers.
- Receive and ask activities.
- The six fixed metrics.
- The two fixed runtime log events.
- Hosting logger integration.
- Signal enablement fast paths.
- Failure, unhandled, restart, and discard boundaries.

Reuse the normal cell state machine. Do not duplicate lifecycle coordination.

Use the normal envelope when no context, baggage, or enabled mailbox timing requires monitoring state.

Keep carriers local. Do not add serialisation, headers, text-map propagation, or activity links.

## Test structure

Use one framework-neutral behavioural project. Reference all three production packages.

- `ActorSystemTests.cs` checks identity, creation, spawn, stop, and disposal.
- `MessagingTests.cs` checks dispatch, senders, asks, behaviour, and detached work.
- `LifecycleTests.cs` checks readiness, stop races, restart, cleanup, and shutdown.
- `SnapshotTests.cs` checks save, restore, failure, and exact storage keys.
- `ActorRegistryTests.cs` checks role-key publication.
- `HostingTests.cs` checks registration, DI, start, logging availability, and host stop.
- `MonitoringTests.cs` checks activities, propagation, metrics, logs, activation, privacy, allocation, and packed artefacts.
- `TestSupport.cs` contains actors, deterministic gates, listeners, a recording logger, and one state store.

Use internal access only for:

- The stop-versus-selection gate.
- Restart-readiness gates.
- Existing outer-loop failure injection.
- Synchronous allocation probes.

Do not add a separate monitoring test or benchmark project.

[Define exact acceptance scenarios](.wayfinder/issues/0010-define-exact-acceptance-scenarios.md) defines core runtime acceptance.

[Define observability acceptance scenarios](.wayfinder/issues/0020-define-observability-acceptance-scenarios.md) defines monitoring acceptance.

## Friend access

Add these grants to `Hollywood`:

```csharp
[assembly: InternalsVisibleTo("Hollywood.Hosting")]
[assembly: InternalsVisibleTo("Hollywood.Monitoring")]
```

Add the test grant only when the required internal checks need it. Add no reverse friend access.

## Dependency direction

```text
Consuming storage adapter ──> Hollywood
Hollywood.Hosting        ──> Hollywood
Hollywood.Monitoring     ──> Hollywood
Hollywood.Tests          ──> Hollywood, Hollywood.Hosting, Hollywood.Monitoring
Hollywood                ──> Microsoft.NETCore.App
```

Use these direct package dependencies:

| Project | Direct dependencies |
|---|---|
| `Hollywood` | No `PackageReference` |
| `Hollywood.Hosting` | Exact-version `Hollywood`; `Microsoft.Extensions.Hosting.Abstractions` `10.0.0` |
| `Hollywood.Monitoring` | Exact-version `Hollywood`; `OpenTelemetry` `1.17.0`; `Microsoft.Extensions.Logging.Abstractions` `10.0.0` |

`Hollywood.Monitoring` must not depend on `Hollywood.Hosting`.

Reject ASP.NET Core, exporters, storage software development kits (SDKs), and all other unapproved direct dependencies.

Publish all three packages for `net10.0`. Use one matching package version.

## Structure to avoid

Do not add projects or folders named:

- `Abstractions`.
- `Application`.
- `Common`.
- `Domain`.
- `Infrastructure`.
- `Models`.
- `Services`.

Do not add separate packages for mailboxes, persistence contracts, registry types, metrics, tracing, logging, or test utilities.

Do not add dispatcher, supervision, transport, cluster, event-sourcing, middleware, health-check, exporter, or dashboard folders.

Do not commit `bin/` or `obj/` directories. Keep prototypes outside the production solution.
