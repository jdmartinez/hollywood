---
id: WF-0014
title: Research OpenTelemetry actor semantic conventions
status: closed
labels:
  - wayfinder:research
assignee: jdmartinez
parent: "[Specify OpenTelemetry-compatible actor observability](0013-specify-opentelemetry-compatible-actor-observability.md)"
blocked_by: []
---

## Question

Which stable OpenTelemetry messaging, tracing, metrics, exception, and logging conventions apply to a local actor mailbox? Define which conventions Hollywood can use directly. Identify each actor-specific attribute that requires the `hollywood.*` namespace. Record unstable conventions and version risks.

## Resolution comments

Research asset: [OpenTelemetry actor semantic conventions](../../docs/research/opentelemetry-actor-semantic-conventions.md).

OpenTelemetry Semantic Conventions `v1.43.0` has no stable actor convention. Its messaging spans, metrics, attributes, and exception events remain Development. Hollywood must not present `messaging.*` telemetry as a stable contract.

Stable generic APIs and conventions cover context, baggage, span kinds, status, metric instrument types, UCUM units, `error.type`, exception-log attributes, and log trace fields. Actor identity, message identity, sender identity, ask response type, lifecycle phase, and failure action have no standard attributes. A later specification must use Hollywood-owned names for each selected concept.

The linked report records candidate `hollywood.*` keys and the version risks. [Define actor tracing and context propagation](0017-define-actor-tracing-and-context-propagation.md) and [Define actor metrics and correlated logs](0018-define-actor-metrics-and-correlated-logs.md) must select the exact names and signal semantics.
