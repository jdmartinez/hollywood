---
id: WF-0020
title: Define observability acceptance scenarios
status: closed
labels:
  - wayfinder:grilling
assignee: jdmartinez
parent: "[Specify OpenTelemetry-compatible actor observability](0013-specify-opentelemetry-compatible-actor-observability.md)"
blocked_by:
  - "[Define monitoring configuration and filtering](0019-define-monitoring-configuration-and-filtering.md)"
---

## Question

Which public behavioural, deterministic lifecycle, context propagation, privacy, package artefact, dependency, logging, metric, activity, allocation, and disabled-runtime checks prove the complete `Hollywood.Monitoring` contract?

## Resolution comments

### Acceptance strategy

Extend the existing framework-neutral behavioural test project across `Hollywood`, `Hollywood.Hosting`, and `Hollywood.Monitoring`. Use the repository's selected test framework when implementation starts.

Use public APIs for normal behavioural checks. Capture signals in process with `ActivityListener`, `MeterListener`, and a recording `ILoggerProvider`. Add one `TracerProvider` smoke check and one `MeterProvider` smoke check for the two `AddHollywoodInstrumentation` overloads. Do not require an exporter, collector, backend, or dashboard.

Use internal access only for these checks:

- The stop-versus-selection gate.
- Restart-readiness gates.
- Existing outer-loop failure injection.
- Synchronous allocation fast-path probes.

Use explicit gates and completion sources for lifecycle ordering. Do not use arbitrary delays. Assert exact operation names, kinds, instrument names, units, event identifiers, fixed bodies, and required fields.

Use a risk-based minimum. Test each distinct public guarantee or failure mode once. Combine related assertions that use one setup. Do not test an exhaustive cross-product of equivalent actor, listener, and outcome states.

### Activity and context scenarios

Use these five scenario groups:

1. **Receive with a carrier.** Send one message with a valid `ActivityContext` and baggage snapshot. Verify `hollywood.actor.receive`, `ActivityKind.Consumer`, the explicit parent, and the four required attributes. Verify the exact trace identifiers, flags, trace state, and remote-parent state. Keep the activity current through awaited handling and synchronous reporting. Restore the previous `Activity.Current` and baggage after processing. Verify that a nested send uses the effective receive context and current baggage.
2. **Receive without a carrier.** Send one message without a valid context. Verify that Hollywood creates no root receive activity. Also send baggage without an activity. Verify that the actor receives the baggage and Hollywood still creates no receive activity.
3. **Sampling omission.** Parameterise an unrecorded activity and a rejected receive activity. Verify that Hollywood does not replace the SDK decision. Verify that a nested send retains the effective incoming context and baggage. Verify that Hollywood does not change trace flags or trace state.
4. **Ask outcomes.** Start an ask with and without a caller activity. Verify `hollywood.actor.ask`, `ActivityKind.Internal`, its three attributes, and target-receive parenting. Verify that enqueue restores the caller's current activity while the ask activity remains open. Parameterise a valid response, cancellation, and wrong response type. Verify status and `error.type`. Use deterministic settlement gates to prove that the first response or cancellation wins. Verify that later responses add no telemetry. An already-cancelled token must create no ask activity or receive activity.
5. **Outcome boundaries.** Parameterise handled, unhandled, and failed messages. Verify `Unset` for handled and unhandled outcomes. Verify `Error` and the selected `error.type` for failure. Verify that Hollywood adds no status description or exception event. Keep a failure log and callback inside the receive activity. Verify that restart and stop create no lifecycle activities. Verify that a pending envelope keeps its carrier through restart. Verify that invalid detached work inherits no Hollywood activity, carrier, or baggage.

These checks also verify that receive timing excludes mailbox wait. They verify that ask and receive outcomes settle independently.

### Metric scenarios

Use these five scenario groups:

1. **Handled message.** Verify one `hollywood.actor.message.processed` count. Verify one processing-duration sample and one mailbox-wait sample. Check `Counter<long>`, `Histogram<double>`, exact units, non-negative fractional seconds, and the two type dimensions.
2. **Unhandled message.** Verify one processed count and one `hollywood.actor.message.unhandled` count. Verify that no failed count exists. Cover the shared automatic or explicit unhandled path once.
3. **Failed message and successful restart.** Verify one processed count, one failed count, both duration samples, and one restart count. Verify the selected `error.type`. Verify that restart dimensions use the failed actor type.
4. **Discard and unsuccessful replacement.** Use stop-first selection and failed replacement readiness. Verify that discarded envelopes emit no message measurements. Verify that an unsuccessful or prevented replacement emits no restart count.
5. **Listener timing.** Attach a duration listener after processing starts and verify that it receives no duration sample. Attach a counter listener before the terminal event and verify that it receives the count. Disable each listener before its defined check point and verify that it receives nothing.

For every metric, verify its exact name, instrument type, unit, and allowed dimensions. Reject actor name, sender, stop reason, failure action, and outcome dimensions.

### Logging scenarios

Use these four scenario groups:

1. **Actor failure.** Verify `Error`, `EventId(1000, "ActorFailure")`, `Actor failure.`, the original exception, and the required structured fields. Parameterise existing failure scenarios to cover `restart`, `stop`, and `continue`. Verify one record for each reportable failure and no record for the original initial-spawn failure. Write the record before the unchanged failure callback. Keep the receive activity current for a message failure. Ignore logger and callback exceptions.
2. **Unhandled message.** Verify `Warning`, `EventId(1001, "UnhandledMessage")`, `Actor message was unhandled.`, no exception, and the three required fields. Emit one record and no failure callback. Keep a current receive activity available for standard provider correlation.
3. **Privacy.** Run the cross-signal hostile-data scenario below. Verify the fixed bodies and exact allowed state. Do not test provider-owned exception redaction.
4. **Logging modes.** Verify Hosting category and level filters. A filtered record must not create a trace fallback. Verify `NullLogger<ActorSystem>` behaviour when Hosting has no logger service. Verify that direct use has no monitoring logger and retains the existing callback and `Trace` fallbacks. Verify that lifecycle-failure records have no Hollywood activity correlation.

The recording provider only verifies that the correct `Activity.Current` exists during the log call. Do not test OpenTelemetry's own log-correlation implementation.

### Activation and public behaviour

Cover these six areas:

1. Reference `Hollywood.Monitoring` without calling `WithMonitoring`. Verify that the normal cell and normal envelope remain selected. Verify that attached listeners receive no actor signals.
2. Call `WithMonitoring` before system creation. Verify that every spawn uses the monitoring cell. Repeated calls must be idempotent. A null extension target must throw `ArgumentNullException` during configuration.
3. Throw from direct and Hosting configuration callbacks. Verify that direct creation returns no system. Verify that Hosting adds no partial service registrations.
4. Call either `AddHollywoodInstrumentation` overload without `WithMonitoring`. Verify valid subscription and no actor signals. Call `WithMonitoring` without either subscription. Verify valid actor operation and available Hosting logs.
5. Verify direct and Hosting parity for traces and metrics. Verify that only Hosting supplies runtime monitoring logs. Verify that Hosting selects monitoring before its first configured actor starts.
6. Create two monitored systems. Verify that both use the shared `Hollywood` activity source and meter. Verify that source versions equal the packed `Hollywood.Monitoring` version.

Reflect over the packed public assemblies. Verify the selected `HollywoodConfigurationBuilder`, `ActorSystem.Create`, Hosting extensions, and `HollywoodMonitoring` members. Verify that there is no options callback, filter API, root-receive option, lifecycle option, post-creation activation, dynamic reload, exporter setup, or Hollywood logging extension.

### Deterministic lifecycle scenarios

Use these four monitoring-specific gated scenarios:

1. Delay message selection after enqueue. Verify that mailbox wait includes the delay. Verify that receive activity and processing duration start only after selection.
2. Delay failure logging and the failure callback. Verify that receive activity and processing duration remain active until synchronous reporting ends.
3. Run selection-first and stop-first outcomes at the cell gate. The selected message must complete and emit its terminal signals. The discarded message must emit no activity, metric, or log.
4. Gate replacement construction, start, and recovery. Verify that the failed receive ends before replacement work. Increment restart only after readiness succeeds. A stop race or readiness failure must prevent the restart count. A pending envelope must retain its original carrier.

Reuse existing runtime acceptance scenarios for ordinary stop, restart, failure precedence, and cleanup behaviour. Do not duplicate them only to exercise Monitoring.

### Disabled-runtime and allocation scenarios

Distinguish these three states:

1. **Package only.** Referencing the package without `WithMonitoring` uses the normal factory, cell, and envelope. It emits no signals and executes no monitoring branch.
2. **Subscription only.** `AddHollywoodInstrumentation` without `WithMonitoring` registers sources but emits no actor signals.
3. **Dormant monitoring.** `WithMonitoring` remains active without a context, baggage, enabled instrument, or enabled logger. It uses the normal envelope and creates no monitoring tags, timestamp state, activity, measurement, structured log state, or monitoring envelope.

Warm each synchronous probe before measurement. Use `GC.GetAllocatedBytesForCurrentThread` on one thread. Compare repeated normal and dormant-monitoring operations. Require zero additional bytes from package-only and dormant fast paths. Probe disabled metric and log branches separately. Do not set a total allocation budget for complete asynchronous actor operations. Do not add a benchmark project or dependency.

Listener observations prove absence of signals. Internal factory, envelope, and branch probes prove the stronger no-monitoring-work contract.

### Cross-signal privacy scenario

Use unique marker values for payload data, sender name, baggage, actor name, and exception data. Make the message's `ToString()` operation throw.

Inspect every activity tag and event, metric tag, and structured log field. Verify these rules:

- Hollywood never calls the message's `ToString()` operation.
- Actor name appears only in the permitted activity and log fields.
- Sender name appears only in the receive activity field.
- Baggage remains propagation data and never becomes a signal field.
- Payload data appears nowhere.
- Metrics contain only the specified type and error dimensions.
- Logs contain no custom trace identifier, span identifier, trace-flags, sender, baggage, payload, exception-message, or stack-trace field.
- A failure log attaches the original exception. Provider-owned exception export remains application policy.

### Packed artefact and dependency checks

Run final package checks against packed `.nupkg` files, not only project files.

1. Verify packages named `Hollywood`, `Hollywood.Hosting`, and `Hollywood.Monitoring`. Require `net10.0` assets and one matching package version.
2. Require `Hollywood.Monitoring` to depend on the exact packed `Hollywood` version, `OpenTelemetry` version `1.17.0`, and `Microsoft.Extensions.Logging.Abstractions` version `10.0.0`.
3. Reject a `Hollywood.Hosting` dependency from `Hollywood.Monitoring`. Reject ASP.NET Core, exporters, storage SDKs, and all other unapproved direct dependencies.
4. Verify that `Hollywood` still has no package dependencies. Verify the existing exact `Hollywood.Hosting` dependency boundary.
5. Inspect assembly references and public namespaces. Keep monitoring implementation types, envelopes, carriers, cells, factories, and configuration state internal.
6. Verify `InternalsVisibleTo("Hollywood.Monitoring")` and the existing Hosting and test grants. Verify that no reverse friend access exists.
7. Verify one public `Hollywood.Monitoring.HollywoodMonitoring` type with the selected constant and three extension methods. Verify source and meter names and versions at runtime.

### Exclusions

Do not require these acceptance checks:

- Every equivalent combination of message outcome, listener state, and activation mode.
- OpenTelemetry SDK, logging-provider, exporter, or collector behaviour that Hollywood does not own.
- Backend queries, dashboards, or timing percentiles.
- A fixed test framework or project layout beyond one behavioural acceptance project.
- A whole-operation allocation threshold.
- Any signal or option that the map places out of scope.

These scenarios are the minimum monitoring acceptance boundary. An implementation can split or parameterise them without changing their required observations.
