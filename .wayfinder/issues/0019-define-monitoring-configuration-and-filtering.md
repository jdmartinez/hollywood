---
id: WF-0019
title: Define monitoring configuration and filtering
status: closed
labels:
  - wayfinder:grilling
assignee: jdmartinez
parent: "[Specify OpenTelemetry-compatible actor observability](0013-specify-opentelemetry-compatible-actor-observability.md)"
blocked_by:
  - "[Define the monitoring package and activation contract](0016-define-monitoring-package-and-activation-contract.md)"
  - "[Define actor tracing and context propagation](0017-define-actor-tracing-and-context-propagation.md)"
  - "[Define actor metrics and correlated logs](0018-define-actor-metrics-and-correlated-logs.md)"
---

## Question

What exact immutable configuration controls traces, metrics, logs, root activities, mailbox depth, actor-type filters, and message-type filters? Define defaults, precedence, validation, direct-use parity, Hosting parity, and the no-signal fast path.

## Resolution comments

### Public interface

Use one fixed global activation operation. Do not expose `MonitoringConfigurationBuilder` or a configuration callback.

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

`WithMonitoring` activates the complete fixed runtime instrumentation for one `ActorSystem`. It selects `MonitoringActorCell` before system creation. Repeated calls are idempotent.

The two `AddHollywoodInstrumentation` overloads subscribe OpenTelemetry to the Hollywood activity source and meter. They do not activate runtime instrumentation. Package installation alone also changes no runtime behaviour.

Do not add a Hollywood logging extension. Applications configure standard OpenTelemetry Logging through `ILoggingBuilder.AddOpenTelemetry`.

### Fixed first-version behaviour

`WithMonitoring` enables the trace, metric, and runtime log behaviour from the preceding decisions. It has no per-signal switches.

A receive activity requires a valid incoming trace context. A tell without such a context does not create a root receive activity. An ask can still create the root ask activity defined by [Define actor tracing and context propagation](0017-define-actor-tracing-and-context-propagation.md).

The first version has no actor filter or message filter. It has no mailbox-depth metric or mailbox-depth configuration. Treat filters and configurable root receive activities as possible later features.

Actors contain no Hollywood monitoring code. Actor application code can use `ILogger<T>` with or without `WithMonitoring`. Hollywood does not configure or filter those records.

### Logging

Hosting resolves `ILogger<ActorSystem>` when it materialises the monitored system. The monitoring cell emits the fixed `ActorFailure` and `UnhandledMessage` records. Standard `ILogger` category, level, and event filters control those records.

A direct `ActorSystem` has no runtime logger because it has no service provider. Direct use still produces traces and metrics. It retains the existing failure observer and `Trace` fallbacks. An actor factory can supply its own `ILogger<T>` independently.

The standard OpenTelemetry logger provider reads `Activity.Current`. Actor and runtime records created during a receive activity therefore use normal trace correlation. Hollywood adds no custom trace fields or log processor.

### Precedence and validation

There are no monitoring values to merge and no precedence rules. `WithMonitoring` is idempotent. A null extension target produces `ArgumentNullException` during configuration.

Activation is only available through `HollywoodConfigurationBuilder` before `ActorSystem` creation. There is no post-creation activation or dynamic reload.

`AddHollywoodInstrumentation` without `WithMonitoring` is valid and produces no Hollywood actor signals. `WithMonitoring` without OpenTelemetry source registration is also valid. Hosting logging remains available in that case.

### Fast paths

`WithMonitoring` always selects `MonitoringActorCell`. It does not later replace a running cell when listeners change.

A tell uses the normal envelope when it has no valid trace context and no baggage. A carried context or baggage uses the monitoring envelope required for propagation.

Each metric instrument checks its enabled state before Hollywood creates tags, timestamps, or measurements. Each runtime log operation calls `ILogger.IsEnabled` before Hollywood creates structured state.

A receive requests an activity only when its envelope has a valid parent context. `ActivitySource.StartActivity` returns `null` when no listener accepts the activity. Hollywood then preserves the incoming carrier without creating activity tags.

When no signal needs data, Hollywood creates no monitoring tags, timestamps, activities, measurements, structured log state, or monitoring envelope.
