---
id: WF-0018
title: Define actor metrics and correlated logs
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

Define exact metric instruments, units, dimensions, update points, lifecycle race rules, mailbox observations, and disabled behaviour. Define structured failure and unhandled-message logs, levels, event identifiers, fields, activity correlation, callback coexistence, and privacy rules.

## Resolution comments

### First-version metrics

Use the shared `Hollywood` meter from [Define the monitoring package and activation contract](0016-define-monitoring-package-and-activation-contract.md). Emit only these six metrics:

| Name | Instrument | Unit | Dimensions |
|---|---|---|---|
| `hollywood.actor.message.processed` | `Counter<long>` | `{message}` | `hollywood.actor.type`, `hollywood.message.type` |
| `hollywood.actor.message.failed` | `Counter<long>` | `{message}` | `hollywood.actor.type`, `hollywood.message.type`, `error.type` |
| `hollywood.actor.message.unhandled` | `Counter<long>` | `{message}` | `hollywood.actor.type`, `hollywood.message.type` |
| `hollywood.actor.restart` | `Counter<long>` | `{restart}` | `hollywood.actor.type`, `error.type` |
| `hollywood.actor.message.processing.duration` | `Histogram<double>` | `s` | `hollywood.actor.type`, `hollywood.message.type` |
| `hollywood.actor.message.mailbox.wait.duration` | `Histogram<double>` | `s` | `hollywood.actor.type`, `hollywood.message.type` |

Use `Type.FullName` for each type value. Use `Type.Name` only when `FullName` is null. Do not use actor name, sender, stop reason, failure action, or message outcome as metric dimensions.

Do not emit live-actor, stopped-actor, or mailbox-depth metrics. Do not maintain gauge state or aggregate measurements across actor systems.

### Message measurements

A processed message is any envelope that the lifecycle gate selects and that reaches a handled, unhandled, or failed outcome. Increment the processed counter once after that terminal outcome. A message discarded before selection produces no processed, failed, unhandled, processing-duration, or mailbox-wait measurement.

Start processing duration immediately before handler selection. End it after the handler and synchronous reporting complete. Include automatic unhandled reporting, failure logging, and failure callback time. Record fractional seconds from the monotonic `Stopwatch` clock.

Increment the failed-message counter once for a behaviour exception or snapshot-save failure. Use the exception selected by the existing failed-message precedence rule. Count the failure when stop prevents restart. Do not count construction, start, recovery, cleanup, or actor-loop failures as failed messages.

Treat explicit `Unhandled(message)` as a pending outcome for the selected envelope. Only the first call in one invocation applies. Use the selected envelope's message type. Emit the warning and increment the unhandled counter only after the handler completes successfully. A later handler failure replaces the pending unhandled outcome. Automatic no-handler detection uses the same path.

### Mailbox wait

Capture enqueue time immediately before a successful mailbox write. End mailbox wait when the lifecycle gate selects that envelope. Include waiting during actor startup and restart. Use the monotonic `Stopwatch` clock and record fractional seconds. A discarded envelope produces no wait sample.

### Restart measurement and races

Increment the restart counter only after replacement construction, start, and recovery succeed. Do not count a replacement that stop prevents or that replacement work fails. Tag a successful restart with the failed actor type and the selected message-failure exception type.

### Metric fast path

When an instrument is not enabled, create no tags, timestamps, or measurements for it. Check a duration instrument when its operation starts. A listener that attaches after the start receives no measurement for that operation. Check a counter when its event occurs.

Package installation without `WithMonitoring` still selects the normal cell. It creates no monitoring state. The configuration decision can disable metric signals independently.

### Structured logs

Use `ILogger<ActorSystem>` from [Define the monitoring package and activation contract](0016-define-monitoring-package-and-activation-contract.md). Emit these two events:

| Event | Level | Body | Exception |
|---|---|---|---|
| `EventId(1000, "ActorFailure")` | `Error` | `Actor failure.` | Original exception |
| `EventId(1001, "UnhandledMessage")` | `Warning` | `Actor message was unhandled.` | None |

The actor-failure state contains:

- `hollywood.actor.name`;
- `hollywood.actor.type`;
- `hollywood.message.type` when available;
- `hollywood.actor.failure.action`;
- `error.type`.

The unhandled-message state contains:

- `hollywood.actor.name`;
- `hollywood.actor.type`;
- `hollywood.message.type`.

Use these fixed failure-action values:

- `restart` when the runtime selects replacement after a message failure;
- `stop` when permanent stop is selected, including replacement and actor-loop failure;
- `continue` when a secondary cleanup failure does not change the lifecycle decision.

The action describes the decision at report time. Do not revise an emitted action. A later stop race can prevent a logged `restart`; that race emits no restart metric.

### Correlation and callback coexistence

Log every post-readiness `ActorFailure` once. Log a secondary failed-spawn cleanup failure once. Do not log the original initial spawn failure because `SpawnAsync` returns it.

Write the failure log before the existing failure callback. Keep the receive activity current while message-failure logging and callback execution run. Invoke the configured callback exactly once with the unchanged `ActorFailure`. Ignore logger and callback exceptions. Never report those observer exceptions as actor failures.

Use the standard OpenTelemetry `ILogger` provider correlation from `Activity.Current`. Do not add custom trace ID, span ID, or trace-flags fields. A current receive activity, including a non-recording activity, correlates its logs. A receive without a valid incoming context has no Hollywood activity and leaves its logs uncorrelated. Lifecycle-failure logs are also uncorrelated because the first version has no lifecycle activities. Do not create an activity only for log correlation.

When monitoring logging is inactive, keep the normal trace fallbacks. Use `Trace.TraceError` when no monitoring logger and no callback exist. Use `Trace.TraceWarning` for an unhandled message when no monitoring logger exists. Suppress these fallbacks when monitoring logging is active. Respect logger level filters without adding a trace fallback.

### Privacy

Use the fixed log bodies and structured fields above. Never record a message payload or call its `ToString()` value. Do not add sender name, baggage, activity tags, or application state.

Include the exact actor name and fully qualified type names. Attach the original exception to a failure log. Do not separately copy its message or stack trace into structured fields. The logging provider can export standard exception message and stack-trace fields. The application owns exception redaction through its logging configuration.
