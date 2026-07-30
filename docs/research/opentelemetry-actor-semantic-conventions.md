# OpenTelemetry actor semantic conventions

## Scope and conclusion

This report uses Semantic Conventions [`v1.43.0`](https://github.com/open-telemetry/semantic-conventions/releases/tag/v1.43.0) and Specification [`v1.59.0`](https://github.com/open-telemetry/opentelemetry-specification/releases/tag/v1.59.0).

A local actor mailbox fits the messaging model conceptually. It has an envelope, producer, destination, consumer, and deferred processing. However, OpenTelemetry has no actor convention. Messaging spans, metrics, attributes, and exception events all remain **Development**. [Messaging definitions and spans](https://github.com/open-telemetry/semantic-conventions/blob/v1.43.0/docs/messaging/messaging-spans.md) [metrics](https://github.com/open-telemetry/semantic-conventions/blob/v1.43.0/docs/messaging/messaging-metrics.md) [exceptions](https://github.com/open-telemetry/semantic-conventions/blob/v1.43.0/docs/messaging/messaging-exceptions.md)

Hollywood can apply stable generic trace, metric, error, exception-log, and log-correlation facilities. Actor-specific semantics require a Hollywood-owned namespace. OpenTelemetry recommends an application prefix when no convention applies. It warns against private names in an existing OpenTelemetry namespace. [Naming rules](https://github.com/open-telemetry/semantic-conventions/blob/v1.43.0/docs/general/naming.md#recommendations-for-application-developers)

## Convention status

| Convention | `v1.43.0` or `v1.59.0` status | Applicability |
|---|---|---|
| Trace API, context, links, status, and `SpanKind` | **Stable**, except marked sections | Use directly. [Trace API](https://github.com/open-telemetry/opentelemetry-specification/blob/v1.59.0/specification/trace/api.md) |
| Baggage API | **Stable** | Carry baggage separately from `ActivityContext`. [Baggage API](https://github.com/open-telemetry/opentelemetry-specification/blob/v1.59.0/specification/baggage/api.md) |
| Metrics API | **Stable**, except marked sections | Use its instrument types. [Metrics API](https://github.com/open-telemetry/opentelemetry-specification/blob/v1.59.0/specification/metrics/api.md) |
| Metric instrument types and UCUM units | **Stable** | Use `s`, `{message}`, `{actor}`, and `{restart}`. [Metric rules](https://github.com/open-telemetry/semantic-conventions/blob/v1.43.0/docs/general/metrics.md#instrument-units) |
| Logs API and data model | **Stable**, except marked sections | Use standard trace and severity fields. [Logs API](https://github.com/open-telemetry/opentelemetry-specification/blob/v1.59.0/specification/logs/api.md) [data model](https://github.com/open-telemetry/opentelemetry-specification/blob/v1.59.0/specification/logs/data-model.md#log-and-event-record-definition) |
| `error.type` | **Stable** | Use directly for failed operations. [Error registry](https://github.com/open-telemetry/semantic-conventions/blob/v1.43.0/docs/registry/attributes/error.md#error-type) |
| `exception.type`, `exception.message`, `exception.stacktrace` on logs | **Stable** | Use through exception-aware logging. [Exception logs](https://github.com/open-telemetry/semantic-conventions/blob/v1.43.0/docs/exceptions/exceptions-logs.md#attributes) |
| Messaging spans and attributes | **Development** | Do not emit `messaging.*` by default. [Messaging spans](https://github.com/open-telemetry/semantic-conventions/blob/v1.43.0/docs/messaging/messaging-spans.md) |
| Messaging metrics | **Development** | Do not claim `messaging.client.*` or `messaging.process.duration` stability. [Messaging metrics](https://github.com/open-telemetry/semantic-conventions/blob/v1.43.0/docs/messaging/messaging-metrics.md) |
| Messaging exception events | **Development** | Do not use `messaging.process.exception`. [Messaging exceptions](https://github.com/open-telemetry/semantic-conventions/blob/v1.43.0/docs/messaging/messaging-exceptions.md) |
| Exception events on spans | Document **Deprecated**; contained `exception` event **Stable** | Use exception logs for new instrumentation. [Span-event deprecation](https://github.com/open-telemetry/semantic-conventions/blob/v1.43.0/docs/exceptions/exceptions-spans.md) |

A Development component can change without compatibility and can be removed. OpenTelemetry says that it should not be used in production. Stable components permit breaking changes only in special circumstances. [Status definitions](https://github.com/open-telemetry/opentelemetry-specification/blob/v1.59.0/specification/document-status.md)

## Conventions Hollywood can use directly

### Tracing and messaging

For each envelope, capture the sending `ActivityContext` and baggage. Start one receive activity with the captured context as its explicit parent. Keep it current while Hollywood awaits actor behaviour. End it when that awaited behaviour ends. The stable trace API defines parent and link semantics. The pinned .NET source supplies an explicit-parent `ActivitySource.StartActivity` overload. [Parent rules](https://github.com/open-telemetry/opentelemetry-specification/blob/v1.59.0/specification/trace/api.md#determining-the-parent-span-from-a-context) [.NET source](https://github.com/dotnet/runtime/blob/d099f075e45d2aa6007a22b71b45a08758559f80/src/libraries/System.Diagnostics.DiagnosticSource/src/System/Diagnostics/ActivitySource.cs#L123-L134)

Stable `Consumer` is a candidate for `Tell` because it represents deferred work where the producer does not wait. Stable `Internal` is a candidate for local `Ask<T>` and lifecycle work. `Client` and `Server` describe remote request-response work. The tracing specification must select each `ActivityKind`. [Stable `SpanKind`](https://github.com/open-telemetry/opentelemetry-specification/blob/v1.59.0/specification/trace/api.md#spankind)

For a later tracing specification, the stable failure mapping is `Error` status plus canonical exception class in `error.type`. Success remains `Unset`. Exception messages are unsuitable status descriptions because they can contain sensitive data. [Stable span status](https://github.com/open-telemetry/opentelemetry-specification/blob/v1.59.0/specification/trace/api.md#set-status) [`error.type`](https://github.com/open-telemetry/semantic-conventions/blob/v1.43.0/docs/registry/attributes/error.md#error-type) [sensitive-data warning](https://github.com/open-telemetry/semantic-conventions/blob/v1.43.0/docs/exceptions/exceptions-logs.md#attributes)

Do not set `server.*` or `network.*`. An in-process mailbox has no server or network peer. Do not set `messaging.system=hollywood`; that attribute is Development. [Messaging attributes](https://github.com/open-telemetry/semantic-conventions/blob/v1.43.0/docs/messaging/messaging-spans.md#messaging-attributes)

### Metrics

No stable messaging metric name applies. Processed, failed, unhandled, restart, stopped, live-actor, processing-duration, mailbox-wait, and mailbox-depth measurements therefore need Hollywood-owned names.

Stable instrument types make `Counter` a candidate for totals, `Histogram` a candidate for durations, and observable gauge a candidate for current values. Stable units make `s`, `{message}`, `{actor}`, and `{restart}` candidates. The metrics specification must select the metric names, instruments, units, and attributes. [Metrics API](https://github.com/open-telemetry/opentelemetry-specification/blob/v1.59.0/specification/metrics/api.md) [UCUM rules](https://github.com/open-telemetry/semantic-conventions/blob/v1.43.0/docs/general/metrics.md#instrument-units)

Actor type and message type are bounded metric-attribute candidates. Actor and sender names can have unbounded cardinality and require a later cardinality decision.

### Exceptions and logging

A later logging specification can apply exception-aware `ILogger` records to failures. It can apply warning records to unhandled messages. An active receive activity supplies log correlation.

The stable log model supplies `TraceId`, `SpanId`, and `TraceFlags`. The OpenTelemetry .NET provider at commit `9440662` reads `Activity.Current` and copies its context. Its OTLP exporter maps an attached exception to the three stable exception attributes. [Trace fields](https://github.com/open-telemetry/opentelemetry-specification/blob/v1.59.0/specification/logs/data-model.md#trace-context-fields) [.NET correlation source](https://github.com/open-telemetry/opentelemetry-dotnet/blob/94406621686005258ea7105e1c3f35466130dd2c/src/OpenTelemetry/Logs/ILogger/OpenTelemetryLogger.cs#L44-L81) [.NET exception mapping](https://github.com/open-telemetry/opentelemetry-dotnet/blob/94406621686005258ea7105e1c3f35466130dd2c/src/OpenTelemetry.Exporter.OpenTelemetryProtocol/Implementation/Serializer/ProtobufOtlpLogSerializer.cs#L214-L219)

Do not duplicate the exception as a span event. Semantic Conventions `v1.43.0` deprecates that signal in favour of exception logs. [Exception span events](https://github.com/open-telemetry/semantic-conventions/blob/v1.43.0/docs/exceptions/exceptions-spans.md) [stable exception logs](https://github.com/open-telemetry/semantic-conventions/blob/v1.43.0/docs/exceptions/exceptions-logs.md)

## Actor-specific concepts

OpenTelemetry has no attributes for these actor concepts. Each concept therefore needs a Hollywood-owned attribute if a later specification includes it.

| Concept | Candidate key | Candidate value |
|---|---|---|
| Actor type | `hollywood.actor.type` | Fully qualified current actor type |
| Actor name | `hollywood.actor.name` | Exact actor name |
| Message type | `hollywood.message.type` | Fully qualified message type |
| Sender name | `hollywood.sender.name` | Exact local sender name |
| Expected ask response type | `hollywood.ask.response.type` | Fully qualified expected `T` |
| Lifecycle phase | `hollywood.actor.lifecycle.phase` | A fixed phase enumeration |
| Failure action | `hollywood.actor.failure.action` | A fixed action enumeration |

The tracing, metrics, and logging specifications must select the exact keys, values, and signals. They should reuse stable `error.type` for exception classification. They should reuse standard log trace fields for correlation.

## Version risks

1. Messaging names, attributes, span kinds, units, and trace structure can change before stability. The `v1.43.0` migration notice still addresses implementations on `v1.24.0` or earlier. [Messaging migration notice](https://github.com/open-telemetry/semantic-conventions/blob/v1.43.0/docs/messaging/README.md)
2. Semantic-convention version selection is itself **Development**. Hollywood has no old messaging telemetry to preserve. It does not need `OTEL_SEMCONV_STABILITY_OPT_IN`. [Version selection](https://github.com/open-telemetry/semantic-conventions/blob/v1.43.0/docs/configuration/version-selection.md) [messaging opt-in rules](https://github.com/open-telemetry/semantic-conventions/blob/v1.43.0/docs/messaging/README.md)
3. Existing span-event instrumentation can migrate with `OTEL_SEMCONV_EXCEPTION_SIGNAL_OPT_IN=logs` or `logs/dup`. Hollywood is new instrumentation and can start with logs only. [Exception migration](https://github.com/open-telemetry/semantic-conventions/blob/v1.43.0/docs/exceptions/exceptions-logs.md)
4. A future stable actor or messaging convention can replace Hollywood-owned names. Source name and version can identify the emitting package through the stable instrumentation-scope model. A later rename is a telemetry-schema migration. [Instrumentation scope](https://github.com/open-telemetry/opentelemetry-specification/blob/v1.59.0/specification/common/instrumentation-scope.md)

## Research conclusion

Stable generic conventions apply to context, baggage, span kinds, status, metric instruments, units, error classification, and log correlation. Messaging spans, metrics, attributes, and exception events do not yet supply a stable contract. Later tickets must select exact span kinds, metric names, and Hollywood-owned attributes.
