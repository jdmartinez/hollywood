---
id: WF-0017
title: Define actor tracing and context propagation
status: closed
labels:
  - wayfinder:grilling
assignee: jdmartinez
parent: "[Specify OpenTelemetry-compatible actor observability](0013-specify-opentelemetry-compatible-actor-observability.md)"
blocked_by:
  - "[Research OpenTelemetry actor semantic conventions](0014-research-opentelemetry-actor-semantic-conventions.md)"
  - "[Prototype MonitoringActorCell substitution](0015-prototype-monitoring-actorcell-substitution.md)"
---

## Question

Define exact receive, ask, and optional lifecycle activity semantics. Specify parent selection, `ActivityContext`, `Baggage`, filtering, sampling, root activities, operation names, kinds, attributes, status, exceptions, timestamps, nested sends, cancellation, wrong response types, restart, stop, and detached asynchronous work.

## Research assets

- [OpenTelemetry actor semantic conventions](../../docs/research/opentelemetry-actor-semantic-conventions.md)
- [Petabridge OpenTelemetry tracing articles](../../docs/research/petabridge-opentelemetry-tracing-articles.md)
- [OpenTelemetry instrumentation filter timing and propagation](../../docs/research/opentelemetry-instrumentation-filter-timing.md)
- [MonitoringActorCell substitution prototype](../../docs/prototypes/monitoring-actorcell-substitution/README.md)

## Resolution comments

### First-version scope

The first version has receive activities and ask activities. It has no send activity. It has no lifecycle activity. Restart and stop create no activities.

Use the `Hollywood` `ActivitySource` from [Define the monitoring package and activation contract](0016-define-monitoring-package-and-activation-contract.md).

### Trace carrier

A monitoring envelope can carry one complete `ActivityContext` and one captured `Baggage` value. Preserve the trace ID, span ID, trace flags, trace state, and remote-parent state without modification. Keep baggage separate from `ActivityContext`.

Capture `Baggage.Current` even when no activity exists. The capture is a value snapshot. A later baggage change does not change an existing envelope.

During valid actor work, a send first uses `Activity.Current.Context`. It uses the invocation's incoming `ActivityContext` when no activity exists. Outside actor work, a send uses `Activity.Current.Context` when one exists. A valid actor invocation and ordinary caller work both capture `Baggage.Current`.

An invalid detached actor invocation suppresses its inherited activity, incoming carrier, baggage, and implicit sender. A detached one-argument send uses `ActorRefs.Nobody`. Detached work does not extend an ended receive activity.

Do not serialise the carrier. Do not use text-map propagation, headers, or `ActivityLink`. These rules cover only local in-process messages.

`Tell` captures the effective carrier and queues it with the envelope. It creates no send activity. It records no trace send timestamp. Mailbox-wait measurement remains a separate metric decision.

### Propagation and sampling

Capture the carrier at send time. The first version has no actor filter or message filter.

Hollywood does not own a sampler or sampling operation. Applications configure the standard OpenTelemetry sampler on `TracerProvider`.

Pass the activity name, kind, explicit parent, and initial attributes to `ActivitySource.StartActivity`. The OpenTelemetry SDK then makes the sampling decision. Do not change the carried trace flags or trace state.

When `StartActivity` returns `null`, keep the incoming carrier as the effective carrier. When it returns a non-recording activity, propagate that activity's context. A rejected root activity creates no new context.

### Receive activity

Use the operation name `hollywood.actor.receive` and `ActivityKind.Consumer` for every selected tell or ask message.

Start the activity immediately before handler selection. Do not backdate it to enqueue time. End it after the awaited handler, automatic `Unhandled`, or failure reporting completes. Awaited `ReceiveAsync` and `SaveAsync` work stays inside the activity. Mailbox wait stays outside the activity.

Use the envelope's valid `ActivityContext` as the explicit parent. Create no receive activity when the envelope has no valid context. The first version has no root receive configuration.

Restore the carried baggage for the awaited receive scope. Restore the previous baggage when that scope ends. A baggage change inside the handler affects later nested sends. Hollywood does not copy baggage into activity attributes or logs.

Use these initial attributes:

| Attribute | Value |
|---|---|
| `hollywood.actor.name` | Exact target actor name |
| `hollywood.actor.type` | Current actor instance type |
| `hollywood.message.type` | Message runtime type |
| `hollywood.sender.name` | Exact envelope sender name |

Use `Type.FullName` for a type value. Use `Type.Name` only when `FullName` is null. An ask receive uses `$ask` as its sender name.

A successful handled message keeps `ActivityStatusCode.Unset`. An unhandled message also keeps `Unset`. A successful handler that requests stop keeps `Unset`.

A behaviour exception, including `OperationCanceledException`, sets `ActivityStatusCode.Error`. A snapshot-save failure also sets `Error`. Use the exception selected by the existing failed-message precedence rules. Set `error.type` to that exception type name.

Do not set a status description. Do not add an exception event. Do not record the exception message, stack trace, message payload, or message `ToString()` value on an activity.

Emit a failure log or unhandled-message warning while the receive activity remains current. Run the existing failure callback inside that same scope. Then end the receive activity. Begin restart or stop work only after the activity ends.

A failed message and its carrier are discarded. Pending envelopes retain their own carriers across a successful restart. The replacement actor processes each pending envelope with its original carrier.

A selected message can finish during stop. Pending messages discarded by stop create no receive activities.

### Ask activity

Use the operation name `hollywood.actor.ask` and `ActivityKind.Internal`.

A monitored local reference starts the ask activity immediately before it creates and queues the ask envelope. The activity uses the effective caller context as parent. It can create a root trace when no parent exists and the SDK accepts the activity.

The envelope carries the ask activity context. If the SDK creates no ask activity, the envelope carries the prior effective caller context. The target receive activity therefore uses the ask activity as parent when that activity exists.

Restore the caller's previous `Activity.Current` immediately after enqueue. Keep the ask activity open internally. Do not leave it current in the caller while the caller waits.

Use these initial attributes:

| Attribute | Value |
|---|---|
| `hollywood.actor.name` | Exact target actor name |
| `hollywood.message.type` | Request runtime type |
| `hollywood.ask.response.type` | Expected `T` type |

Use the same type-name rule as receive activities. Do not add `hollywood.actor.type` to an ask activity. The target can restart before message processing.

An already-cancelled token creates no ask activity, reply reference, envelope, or monitoring record. It returns a cancelled task and queues no message.

The first terminal event ends the ask activity at the time that event wins settlement. A valid first response keeps `ActivityStatusCode.Unset`. Cancellation sets `ActivityStatusCode.Error` and `error.type=System.OperationCanceledException`. A wrong response type sets `Error` and `error.type=System.InvalidCastException`.

Do not set a status description. Do not add an exception event. Ignore every later response without additional telemetry.

Ask and receive outcomes are independent. A valid response completes the ask successfully even when the handler later fails. A handler failure does not complete the ask. Cancellation does not remove or cancel actor work. A wrong response type fails the ask even when the handler then completes successfully.

An ask to a monitored stopping or stopped local reference creates an ask activity and waits for cancellation. An ask without a cancellable token can therefore keep that activity open without a limit. An ask to `ActorRefs.Nobody` creates no activity because `Nobody` belongs to no actor system.

### Lifecycle work

The first version has no lifecycle operation names, attributes, activities, or configuration. It keeps no monitoring carrier for construction, `PreStartAsync`, recovery, or `PostStopAsync`.

A send from lifecycle code follows the normal caller rule. It captures only the `Activity.Current` and `Baggage.Current` available at that call. Hollywood does not link lifecycle work automatically to spawn, restart, or stop.
