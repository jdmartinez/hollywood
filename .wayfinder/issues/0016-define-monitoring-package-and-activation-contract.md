---
id: WF-0016
title: Define the monitoring package and activation contract
status: closed
labels:
  - wayfinder:grilling
assignee: jdmartinez
parent: "[Specify OpenTelemetry-compatible actor observability](0013-specify-opentelemetry-compatible-actor-observability.md)"
blocked_by:
  - "[Prototype MonitoringActorCell substitution](0015-prototype-monitoring-actorcell-substitution.md)"
---

## Question

What exact public and internal contracts let `Hollywood.Monitoring` select `MonitoringActorCell` before the first spawn? Define direct `ActorSystem` activation, `Hollywood.Hosting` activation, package dependencies, friend-assembly access, source names, immutable options, and invalid activation states.

## Research asset

[Akka.NET configuration and monitoring builders](../../docs/research/akka-configuration-and-monitoring-builders.md)

## Resolution comments

Replace the public `ActorSystem` constructor and `ActorRuntimeBuilder` with one shared configuration builder. `Hollywood` owns this public interface:

```csharp
namespace Hollywood;

public sealed class HollywoodConfigurationBuilder
{
    internal HollywoodConfigurationBuilder();

    public HollywoodConfigurationBuilder WithStateStore(
        IActorStateStore stateStore);

    public HollywoodConfigurationBuilder WithFailureHandler(
        Action<ActorFailure> handler);
}

public sealed class ActorSystem : IAsyncDisposable
{
    internal ActorSystem(/* selected immutable runtime configuration */);

    public static ActorSystem Create(
        Action<HollywoodConfigurationBuilder>? configure = null);

    // Existing spawn, stop, and disposal operations remain.
}
```

The builder constructor is internal. The builder has no public `Build` operation. `ActorSystem.Create` creates the builder, runs the callback, freezes the configuration, and creates the system. A callback failure propagates unchanged and creates no system. `WithStateStore` and `WithFailureHandler` replace their previous values.

`Hollywood.Hosting` uses the same builder:

```csharp
namespace Hollywood.Hosting;

public static class HollywoodHostingExtensions
{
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
}
```

`AddHollywood` runs the callback before it registers services. A callback failure propagates unchanged and adds no services. The resulting registrations create one singleton `ActorSystem`. DI passes its root `IServiceProvider` while it materialises the immutable runtime configuration. The hosted service spawns configured actors only after the singleton has selected its cell factory.

`Hollywood.Monitoring` adds this public interface:

```csharp
namespace Hollywood.Monitoring;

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

[Define monitoring configuration and filtering](0019-define-monitoring-configuration-and-filtering.md) supersedes the earlier callback design. `WithMonitoring` has no callback or options. Repeated calls are idempotent. The system does not support reload.

`HollywoodConfigurationBuilder` has this internal seam:

```csharp
internal void SetActorCellFactory(
    Func<IServiceProvider?, ActorCellFactory> factory);
```

`WithMonitoring` uses friend-assembly access to set a provider for `MonitoringActorCell`. Direct creation supplies a null service provider. Hosting supplies its root service provider. Materialisation produces one `ActorCellFactory`, which `ActorSystem` stores in a readonly field. Every spawn uses that factory. The normal factory remains the default. The seam does not expose actor cells, factories, runtime extensions, or setup objects publicly.

`Hollywood.Monitoring` can derive `MonitoringActorCell` from the internal normal cell and use the narrow operations accepted by [Prototype MonitoringActorCell substitution](0015-prototype-monitoring-actorcell-substitution.md). The local actor reference delegates envelope creation, enqueue, and ask reply-reference creation to the selected cell. Monitoring owns its envelope, carrier, configuration, sources, logger integration, and signal operations.

Add these friend assemblies to `Hollywood`:

```csharp
[assembly: InternalsVisibleTo("Hollywood.Hosting")]
[assembly: InternalsVisibleTo("Hollywood.Monitoring")]
```

No reverse friend access is required.

Publish `Hollywood.Monitoring` for `net10.0`. Publish it with the same version as `Hollywood` and `Hollywood.Hosting`. It has these direct dependencies:

- The exact matching version of `Hollywood`.
- `Microsoft.Extensions.Logging.Abstractions` version `10.0.0`.
- `OpenTelemetry` version `1.17.0`.

`Hollywood.Monitoring` does not depend on `Hollywood.Hosting`. `Hollywood` keeps no `PackageReference`. `Hollywood.Hosting` keeps its existing exact dependency on `Hollywood` and its `Microsoft.Extensions.Hosting.Abstractions` version `10.0.0` dependency.

Create one static `ActivitySource` and one static `Meter` for the process. Both use `HollywoodMonitoring.SourceName`. Both use the `Hollywood.Monitoring` package version as the source version. Multiple monitored systems share these sources but keep separate immutable configuration and runtime state.

The two `AddHollywoodInstrumentation` overloads call standard OpenTelemetry `AddSource` and `AddMeter` registration for `HollywoodMonitoring.SourceName`. They do not activate runtime monitoring. They do not configure exporters or OpenTelemetry Logging. Applications configure OpenTelemetry Logging through `ILoggingBuilder.AddOpenTelemetry`.

Hosting resolves `ILogger<ActorSystem>` from DI when it materialises Monitoring. It uses `NullLogger<ActorSystem>` when the service is absent. A direct system has no service provider and emits no Monitoring logs. Its traces and metrics remain available. Its existing failure handler remains available.

Use these activation-state rules:

- Package installation alone keeps the normal cell and changes no runtime behaviour.
- `WithMonitoring` selects `MonitoringActorCell` before the system exists.
- A later `WithMonitoring` call is idempotent.
- There is no post-creation or post-spawn activation API.
- `AddHollywoodInstrumentation` without `WithMonitoring` is valid and produces no actor signals.
- `WithMonitoring` without `AddHollywoodInstrumentation` is valid. Hosting logs remain available.
- A missing Hosting logger is valid and selects `NullLogger<ActorSystem>`.
- A null extension target fails during configuration.
- A configuration callback failure leaves no direct system or partial Hosting registration.
