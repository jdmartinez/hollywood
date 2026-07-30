---
id: WF-0015
title: Prototype MonitoringActorCell substitution
status: closed
labels:
  - wayfinder:prototype
assignee: jdmartinez
parent: "[Specify OpenTelemetry-compatible actor observability](0013-specify-opentelemetry-compatible-actor-observability.md)"
blocked_by: []
---

## Question

Can `Hollywood.Monitoring` replace the normal `ActorCell` and observe send, receive, ask, lifecycle, failure, unhandled-message, and mailbox boundaries without monitoring branches in the normal cell? Validate awaited context flow, filtered context continuity, detached-work invalidation, stop and restart ordering, and the fully disabled allocation path.

## Prototype asset

[MonitoringActorCell substitution prototype](../../docs/prototypes/monitoring-actorcell-substitution/README.md)

Run all seven deterministic checks:

```sh
dotnet run --project docs/prototypes/monitoring-actorcell-substitution -- --all
```

All seven checks pass locally. The user accepted the substitution model after interactive review.

## Resolution comments

Use one immutable cell factory for each `ActorSystem`. Activation selects the normal `ActorCell` or `MonitoringActorCell` before the first spawn. Package installation alone selects the normal cell. A restart keeps the selected cell, actor reference, name, and mailbox. It replaces only the actor instance.

Make the local actor reference delegate envelope creation, enqueue, and `Ask<T>` reply-reference creation to its selected cell. The current direct actor-reference-to-mailbox path cannot observe send context or create a monitored ask reply reference.

Let `MonitoringActorCell` reuse the normal cell state machine and override narrow internal operations for envelope creation, receive invocation, ask completion, lifecycle work, failure reporting, unhandled-message reporting, and mailbox changes. The normal cell contains no monitoring condition, monitoring carrier, or monitoring allocation.

Use the normal envelope when propagation is inactive or no context exists. Use a monitoring-owned envelope with `ActivityContext` and `Baggage` when propagation requires it. Add an enqueue timestamp only when a selected mailbox measurement requires it.

Keep one invalidatable invocation across awaited actor work. A filtered receive keeps its incoming carrier without creating an activity. Nested awaited sends use that carrier. After the awaited operation ends, invalidation makes detached sends use `ActorRefs.Nobody` and suppresses stale actor context. Detached `Become`, `Stop`, and `SaveAsync` calls remain invalid.

End one monitored ask activity on the first response, cancellation, or wrong response type. Ignore later responses. Keep `Tell` and `Ask<T>` at the same FIFO mailbox priority.

Keep failure and unhandled-message records inside the active receive scope. End the receive scope before failed-instance `PostStopAsync`. Run replacement construction, `PreStartAsync`, and recovery in that order. A stop during failed-instance cleanup prevents replacement.

The prototype's warmed `Tell` check measured the same allocation count for normal `ActorCell` and fully disabled `MonitoringActorCell`. It created no carrier or monitoring record. [Define observability acceptance scenarios](0020-define-observability-acceptance-scenarios.md) must define the production benchmark method and limits.
