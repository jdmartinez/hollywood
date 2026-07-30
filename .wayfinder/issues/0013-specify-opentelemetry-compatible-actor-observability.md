---
id: WF-0013
title: Specify OpenTelemetry-compatible actor observability
status: closed
labels:
  - wayfinder:map
assignee:
parent:
blocked_by: []
---

## Destination

Publish an implementation-ready actor-observability specification for `Hollywood.Monitoring`. Keep `SPEC.md`, `ACTOR_ARCHITECTURE.md`, `ACTOR_STRUCTURE.md`, and the accepted ADR aligned.

## Notes

- Domain: local actor observability through traces, metrics, and correlated failure or warning records.
- For each session, use `/grilling` and `/domain-modeling`. Also use `/research` or `/prototype` when the issue label requires it.
- Write all documentation in UK English. Follow ASD-STE100 Simplified Technical English.
- This effort carries the final documentation alignment into the map. It does not implement production packages.
- Use [Phobos observability architecture](../../docs/research/phobos-observability-architecture.md) as primary prior research.
- `Hollywood.Monitoring` supplies a replacement `MonitoringActorCell`. The normal `ActorCell` contains no monitoring branches or monitoring allocations.
- Activation occurs before the first spawn. Package installation alone changes no runtime behaviour.
- Separate runtime activation from OpenTelemetry source subscription.
- `Hollywood.Monitoring` owns `ActivitySource`, `Meter`, `ILogger` integration, context carriers, and fixed signal behaviour.
- Use `Hollywood` as the `ActivitySource` and `Meter` name. Use the `Hollywood.Monitoring` package version as the source version.
- `Hollywood.Monitoring` supplies `AddHollywoodInstrumentation` for standard trace-source and meter subscription. Applications own OpenTelemetry Logging and exporters.
- `Hollywood.Monitoring` depends on the exact matching `Hollywood` version, `OpenTelemetry` version `1.17.0`, and `Microsoft.Extensions.Logging.Abstractions` version `10.0.0`. It does not depend on `Hollywood.Hosting`.
- Support direct `ActorSystem` use and `Hollywood.Hosting` use.
- `WithMonitoring` has no callback or options. It activates fixed instrumentation for one `ActorSystem`. Do not add dynamic reload.
- Propagate `ActivityContext` and `Baggage` across the mailbox. Preserve incoming context when SDK sampling omits a receive activity.
- Trace only receive operations whose messages carry context. Do not support root receive activities in the first version.
- `Tell` propagates context without a send activity. `Ask<T>` has a caller activity that ends on response, cancellation, or response-type failure.
- Do not include lifecycle activities in the first version.
- Do not include mailbox-depth measurement in the first version.
- Let traces include actor names. Do not use actor names as metric dimensions.
- Never record message payloads or message `ToString()` values.
- Do not add actor or message filters in the first version.
- Use `ILogger` only for failures and unhandled messages. Keep the existing `ActorSystem.onFailure` contract.
- Cover only runtime-awaited actor work. Detached work does not extend an actor receive activity.
- When monitoring is absent, the normal runtime performs no monitoring checks or allocations.

## Decisions so far

<!-- Closed child issues are indexed here. -->

- [Research OpenTelemetry actor semantic conventions](0014-research-opentelemetry-actor-semantic-conventions.md) — Use stable generic telemetry rules and Hollywood-owned actor names; messaging conventions remain Development.
- [Prototype MonitoringActorCell substitution](0015-prototype-monitoring-actorcell-substitution.md) — Select one cell before spawn; the monitoring cell owns signal boundaries and preserves the normal cell fast path.
- [Define the monitoring package and activation contract](0016-define-monitoring-package-and-activation-contract.md) — Use one shared configuration builder, pre-creation cell selection, one OpenTelemetry-native package, and automatic Hosting logging.
- [Define actor tracing and context propagation](0017-define-actor-tracing-and-context-propagation.md) — Use processing-only receive activities, caller ask activities, independent carrier propagation, SDK sampling, and no first-version lifecycle activities.
- [Define actor metrics and correlated logs](0018-define-actor-metrics-and-correlated-logs.md) — Use six basic metrics, two structured log events, standard activity correlation, bounded dimensions, and instrument fast paths.
- [Define monitoring configuration and filtering](0019-define-monitoring-configuration-and-filtering.md) — Use fixed global activation, native OpenTelemetry and logging controls, and no first-version monitoring options.
- [Define observability acceptance scenarios](0020-define-observability-acceptance-scenarios.md) — Use a risk-based behavioural suite with deterministic signal, lifecycle, privacy, package, and zero-additional-allocation checks.
- [Publish the actor observability specification](0021-publish-actor-observability-specification.md) — Align the five implementation sources with the fixed package, interface, signal, privacy, and acceptance contracts.

## Not yet specified

None.

## Out of scope

- Lifecycle activities. Revisit them in a separate effort when runtime evidence requires them.
- Exporters, collectors, dashboards, and backend-specific configuration.
- Cluster operation, remoting, network context serialisation, discovery, and multi-node behaviour.
- Actor paths, hierarchy filters, routers, stash, dead letters, persistence events, and scheduler instrumentation.
- Message payloads and message `ToString()` values in traces, metrics, or logs.
- Dynamic configuration reload and post-spawn activation.
- Actor filters, message filters, and configurable root receive activities. Revisit them when runtime evidence requires them.
- Live-actor, stopped-actor, and mailbox-depth metrics. [Define actor metrics and correlated logs](0018-define-actor-metrics-and-correlated-logs.md) keeps the first version to six basic metrics.
- A public monitoring API on `Actor`, `Self`, or `ActorInvocation`.
- Full API or naming compatibility with proprietary Phobos packages.

## Resolution comments

The decision map is complete. The published specification, architecture, structure guide, glossary, and accepted ADR now define one implementation-ready observability boundary.
