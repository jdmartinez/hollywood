# Akka.NET OpenTelemetry-compatible observability

## Scope and confidence

This report uses the current stable Akka.NET `1.5.70` packages and their immutable source revisions. `Akka` and `Akka.Streams` identify source commit [`d484572`](https://github.com/akkadotnet/akka.net/tree/d48457256ebeaccca7f7add4f6d27b5b5a7ec931). `Akka.Hosting` identifies [`7edccfa`](https://github.com/akkadotnet/Akka.Hosting/tree/7edccfaeb80c2ccbe72d20ffab00a86712f6523c). Package versions and dependencies come from the official [`Akka`](https://www.nuget.org/packages/Akka/1.5.70), [`Akka.Streams`](https://www.nuget.org/packages/Akka.Streams/1.5.70), and [`Akka.Hosting`](https://www.nuget.org/packages/Akka.Hosting/1.5.70) metadata.

**Stable public fact** below means documented behaviour or a public API in `1.5.70`. **Version-specific** means an implementation detail, internal API, or conflicting first-party evidence.

## What Akka.NET provides

| Signal | Stable public provision | Enablement | Important limit |
|---|---|---|---|
| Logs | `Akka.Hosting` bridges Akka log events to `Microsoft.Extensions.Logging`. It adds `AddAkkaTraceCorrelation()` for OpenTelemetry log records. | Configure `LoggerFactoryLogger`, then add the Akka processor before exporters. [Official setup](https://github.com/akkadotnet/Akka.Hosting/blob/7edccfaeb80c2ccbe72d20ffab00a86712f6523c/README.md#L633-L669) | This correlates a log with an activity already active when Akka creates the log event. It does not itself trace message handling. |
| Traces | `Akka.Streams` emits per-stage `Activity` spans from the `Akka.Streams` source. | Register `.AddSource("Akka.Streams")`; no HOCON is needed. [Official documentation](https://github.com/akkadotnet/akka.net/blob/d48457256ebeaccca7f7add4f6d27b5b5a7ec931/docs/articles/streams/stream-tracing.md#L12-L25) [configuration](https://github.com/akkadotnet/akka.net/blob/d48457256ebeaccca7f7add4f6d27b5b5a7ec931/docs/articles/streams/stream-tracing.md#L115-L124) | Core actors have no equivalent public actor `ActivitySource` and no automatic receive span. |
| Metrics | Core can publish actor start, stop, and restart events on its local `EventStream`. | Set `akka.actor.telemetry.enabled = on` and subscribe to `IActorTelemetryEvent`. [setting](https://github.com/akkadotnet/akka.net/blob/d48457256ebeaccca7f7add4f6d27b5b5a7ec931/src/core/Akka/Actor/Settings.cs#L305-L314) [event API](https://github.com/akkadotnet/akka.net/blob/d48457256ebeaccca7f7add4f6d27b5b5a7ec931/src/core/Akka/Actor/ActorTelemetry.cs#L14-L97) | These are Akka events, not `System.Diagnostics.Metrics` instruments. `1.5.70` defines no public Akka `Meter` source or `AddMeter` name. The source explicitly excludes mailbox size and message rates. [scope statement](https://github.com/akkadotnet/akka.net/blob/d48457256ebeaccca7f7add4f6d27b5b5a7ec931/src/core/Akka/Actor/ActorTelemetry.cs#L14-L22) |

`Akka.Hosting` depends on `OpenTelemetry` version `1.10.0` or later. It does not include an exporter. Applications must select and configure an exporter package. [Project dependency](https://github.com/akkadotnet/Akka.Hosting/blob/7edccfaeb80c2ccbe72d20ffab00a86712f6523c/src/Akka.Hosting/Akka.Hosting.csproj#L8-L16) OpenTelemetry .NET uses `AddSource` for `ActivitySource` names and `AddMeter` for `Meter` names. [Official builder reference](https://github.com/open-telemetry/opentelemetry-dotnet/blob/2eeede10c1bb7b87f3f6f70264a804d8ee9de948/docs/builders/sdk-create-tracer-provider-builder.md#L84-L102)

The minimum supported log setup is:

```csharp
builder.Logging.AddOpenTelemetry(options =>
{
    options.AddAkkaTraceCorrelation(); // before exporters
    options.AddOtlpExporter();
});

builder.Services.AddAkka("MySystem", akka =>
    akka.ConfigureLoggers(loggers =>
    {
        loggers.ClearLoggers();
        loggers.AddLoggerFactory();
    }));
```

`ConfigureLoggers`, `ClearLoggers`, and `AddLoggerFactory` are public Akka.Hosting APIs. [Source](https://github.com/akkadotnet/Akka.Hosting/blob/7edccfaeb80c2ccbe72d20ffab00a86712f6523c/src/Akka.Hosting/LoggingExtensions.cs#L15-L64) OpenTelemetry tracing is separate: add `.AddSource("Akka.Streams")` only when the application uses `Akka.Streams`.

## Activity sources and propagation

`Akka.Streams` is the only built-in source found in these packages. Its source name is `Akka.Streams`, and its version is the assembly version. Stage spans use `ActivityKind.Internal`. Their operation names start with `akka.stream.stage`; tags include `stream.stage.type` and, for fan-in, `stream.fan_in.links`. [Source definition](https://github.com/akkadotnet/akka.net/blob/d48457256ebeaccca7f7add4f6d27b5b5a7ec931/src/core/Akka.Streams/Implementation/StreamsDiagnostics.cs#L18-L51) [span creation](https://github.com/akkadotnet/akka.net/blob/d48457256ebeaccca7f7add4f6d27b5b5a7ec931/src/core/Akka.Streams/Implementation/Fusing/GraphInterpreter.cs#L947-L989)

Streams capture context per element at ingress. They preserve it across asynchronous stages and fan-out. Fan-in uses the first context as parent and additional contexts as `ActivityLink`s. Untraced background sources emit no spans. Context does not cross `SourceRef` or `SinkRef` network boundaries. [Propagation and limits](https://github.com/akkadotnet/akka.net/blob/d48457256ebeaccca7f7add4f6d27b5b5a7ec931/docs/articles/streams/stream-tracing.md#L27-L43) [fan-in rules](https://github.com/akkadotnet/akka.net/blob/d48457256ebeaccca7f7add4f6d27b5b5a7ec931/docs/articles/streams/stream-tracing.md#L95-L104)

Core actor messages do **not** carry trace context. The released `Envelope` contains only `Message` and `Sender`. Receive does not extract or restore an `ActivityContext`. [Envelope](https://github.com/akkadotnet/akka.net/blob/d48457256ebeaccca7f7add4f6d27b5b5a7ec931/src/core/Akka/Actor/Message.cs#L12-L53) [receive boundary](https://github.com/akkadotnet/akka.net/blob/d48457256ebeaccca7f7add4f6d27b5b5a7ec931/src/core/Akka/Actor/ActorCell.DefaultMessages.cs#L57-L99) The Akka.Streams guide says commercial Phobos supplies actor-mailbox propagation and automatic actor instrumentation. [Official limitation](https://github.com/akkadotnet/akka.net/blob/d48457256ebeaccca7f7add4f6d27b5b5a7ec931/docs/articles/streams/stream-tracing.md#L106-L113)

Akka log events capture `Activity.Current.Context` when the **log event** is created. `LoggerFactoryLogger` carries that value to the OpenTelemetry processor. [Akka capture](https://github.com/akkadotnet/akka.net/blob/d48457256ebeaccca7f7add4f6d27b5b5a7ec931/src/core/Akka/Event/LogEvent.cs#L42-L87) [Hosting bridge](https://github.com/akkadotnet/Akka.Hosting/blob/7edccfaeb80c2ccbe72d20ffab00a86712f6523c/src/Akka.Hosting/Logging/LoggerFactoryLogger.cs#L63-L101) The processor copies trace ID, span ID, and flags into the `LogRecord`. [Processor](https://github.com/akkadotnet/Akka.Hosting/blob/7edccfaeb80c2ccbe72d20ffab00a86712f6523c/src/Akka.Hosting/Logging/AkkaTraceContextProcessor.cs#L31-L75)

**Version-specific uncertainty:** the official demo says a sender's trace reaches actor logs. [Demo claim](https://github.com/akkadotnet/Akka.Hosting/blob/7edccfaeb80c2ccbe72d20ffab00a86712f6523c/src/Examples/Akka.Hosting.OpenTelemetry.Demo/Actors/TraceDemoActor.cs#L18-L43) This conflicts with the released envelope and receive source above. Treat sender-to-actor correlation as unsupported unless an application or separate instrumentor explicitly carries the context. The log processor also uses reflection to set properties with internal setters and silently keeps only attributes if reflection fails. This makes that part sensitive to OpenTelemetry versions. [Implementation](https://github.com/akkadotnet/Akka.Hosting/blob/7edccfaeb80c2ccbe72d20ffab00a86712f6523c/src/Akka.Hosting/Logging/AkkaTraceContextProcessor.cs#L112-L131)

## Failures and unhandled messages

A receive exception suspends the actor and sends the exception to its supervisor. The default strategy stops initialisation, kill, and death-pact failures, and restarts for other exceptions. [Failure transfer](https://github.com/akkadotnet/akka.net/blob/d48457256ebeaccca7f7add4f6d27b5b5a7ec931/src/core/Akka/Actor/ActorCell.FaultHandling.cs#L223-L247) [default decision](https://github.com/akkadotnet/akka.net/blob/d48457256ebeaccca7f7add4f6d27b5b5a7ec931/src/core/Akka/Actor/SupervisorStrategy.cs#L81-L93)

The supervisor publishes a warning for `Resume` and an error for `Restart` or `Stop`; each record includes the exception and actor path. It does not log `Escalate` at that point. [Failure logging](https://github.com/akkadotnet/akka.net/blob/d48457256ebeaccca7f7add4f6d27b5b5a7ec931/src/core/Akka/Actor/SupervisorStrategy.cs#L134-L178) With the Hosting bridge, these become OpenTelemetry-compatible logs. If lifecycle telemetry is enabled, successful restart also publishes `ActorRestarted`, with subject, actor type, optional type override, and exception reason. [Event shape](https://github.com/akkadotnet/akka.net/blob/d48457256ebeaccca7f7add4f6d27b5b5a7ec931/src/core/Akka/Actor/ActorTelemetry.cs#L77-L97) This event is local and is not exported automatically.

An unsupported message publishes `UnhandledMessage` with the original message, sender, and recipient. An unhandled `Terminated` message throws `DeathPactException` instead. [Actor behaviour](https://github.com/akkadotnet/akka.net/blob/d48457256ebeaccca7f7add4f6d27b5b5a7ec931/src/core/Akka/Actor/ActorBase.cs#L234-L251) `akka.actor.debug.unhandled = on` converts the event to a debug log. [Conversion](https://github.com/akkadotnet/akka.net/blob/d48457256ebeaccca7f7add4f6d27b5b5a7ec931/src/core/Akka/Event/LoggingBus.cs#L147-L151) [message text](https://github.com/akkadotnet/akka.net/blob/d48457256ebeaccca7f7add4f6d27b5b5a7ec931/src/core/Akka/Event/LoggingBus.cs#L302-L324) Export still depends on the configured log level and exporter. There is no built-in unhandled-message span or metric.

## Lessons for this repository's minimum local actor runtime

1. **Keep the runtime vendor-neutral.** Use one `System.Diagnostics.ActivitySource` and one `System.Diagnostics.Metrics.Meter`; do not reference the OpenTelemetry SDK from the core runtime. Applications can subscribe with standard `AddSource` and `AddMeter` APIs.
2. **Put context in the envelope.** Capture a nullable `ActivityContext` in `Tell` and start one receive activity with that explicit parent. This is the smallest correct way to cross a mailbox boundary. Do not depend on `AsyncLocal` flow. Use text-map injection only if a future remote transport needs serialised propagation; the official OpenTelemetry messaging example injects at send and extracts before a consumer activity. [Sender](https://github.com/open-telemetry/opentelemetry-dotnet/blob/2eeede10c1bb7b87f3f6f70264a804d8ee9de948/examples/MicroserviceExample/Utils/Messaging/MessageSender.cs#L15-L55) [receiver](https://github.com/open-telemetry/opentelemetry-dotnet/blob/2eeede10c1bb7b87f3f6f70264a804d8ee9de948/examples/MicroserviceExample/Utils/Messaging/MessageReceiver.cs#L17-L58)
3. **Keep signals small.** Start with receive duration plus counters for processed, failed, restarted, and unhandled messages. Use actor type and message type as bounded tags. Do not use actor names, paths, exception messages, or message values as metric tags.
4. **Use one canonical event for failures.** Include actor identity, actor type, message type, lifecycle phase, exception, and restart decision. Derive the error log and counters from that event. Do not record message payloads.
5. **Report unsupported messages explicitly.** Publish an unhandled event containing message type, sender, and recipient. Discard the message without restart, as this repository already specifies. Let Hosting adapt that event to `ILogger`; do not add an OpenTelemetry dependency to the runtime.
6. **Make all instrumentation opt-in and cheap.** Check `ActivitySource.HasListeners()` before extra work. Do not create orphan receive spans when no parent context exists unless an operator explicitly asks for standalone actor traces. Akka.Streams uses the same no-listener and no-parent policy. [Source behaviour](https://github.com/akkadotnet/akka.net/blob/d48457256ebeaccca7f7add4f6d27b5b5a7ec931/src/core/Akka.Streams/Implementation/StreamsDiagnostics.cs#L18-L28)

The main design warning is clear: log correlation is not message propagation. The envelope must own trace continuity because it is the durable boundary between send and receive.
