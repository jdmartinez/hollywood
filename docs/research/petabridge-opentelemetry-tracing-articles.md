# Petabridge OpenTelemetry tracing articles

## Scope

This report examines two first-party Petabridge articles:

- [Visualize Your Akka.Streams Graphs with OpenTelemetry](https://petabridge.com/blog/akkadotnet-streams-opentelemetry-tracing/), 18 June 2026.
- [How We Made Phobos 2.4's OpenTelemetry Usage 62% Faster](https://petabridge.com/blog/phobos-2.4-opentelemetry-optimizations/), 21 July 2023.

The report prioritises Phobos actor tracing semantics. It uses the following evidence labels:

- **Documented**: Petabridge documentation or disclosed Phobos code states the behaviour.
- **Primary-source inference**: official Akka.NET or OpenTelemetry source supports the conclusion.
- **Unknown**: public sources do not establish the detail.

The optimisation article shows proprietary Phobos code from the `2.3.1` optimisation baseline. It does not publish the complete `2.4.0` implementation. Current Phobos source remains proprietary. Therefore, historical code does not prove every current implementation detail. [Optimisation article](https://petabridge.com/blog/phobos-2.4-opentelemetry-optimizations/#opentelemetrytracing-optimizations) [Phobos `2.4.0` release notes](https://phobos.petabridge.com/articles/releases/RELEASE_NOTES.html#240-july-18th-2023)

## Conclusions

| Topic | Finding | Evidence |
|---|---|---|
| Actor trace context propagation | Phobos carries a prior `SpanContext`, baggage, and a send timestamp with an actor message. The receiver uses the context during message processing. | **Documented** |
| Receive-span parent | In the disclosed `2.3.1` code, a supplied context is the explicit parent. No supplied context creates a root span. | **Documented, historical** |
| Baggage | Phobos envelopes contain baggage. The disclosed receive code assigns that baggage to `Baggage.Current`. | **Documented, historical and current API** |
| Sampling and filtering | Phobos message filtering and OpenTelemetry head sampling are separate decisions. `SpanContext` carries trace flags. The exact Phobos decision order is unknown. | **Documented types; inferred separation** |
| Root traces | Phobos can start a root receive span when no parent context exists and filtering accepts the message. | **Documented, historical; current filtering documented** |
| Send timestamp | The disclosed code backdates the receive span to the send time. It uses UTC ticks, not a monotonic timestamp. | **Documented, historical** |
| Mailbox wait | Public sources establish a send-to-receive interval. They do not establish a duration-bearing `waiting` event. OpenTelemetry events are timestamped points. | **Documented intent; exact current encoding unknown** |
| Receive processing | The receive span ends when the receive method exits. Awaited `ReceiveAsync` work remains inside the actor receive lifetime. | **Documented** |
| `Ask<T>` | Phobos creates a sender-side ask span and a receiver-side receive span. The ask span records duration, timeout, and exceptions. | **Documented** |
| Detached asynchronous work | Awaited receive work is covered. Public Phobos sources do not define the lifetime or cleanup rules for fire-and-forget work. | **Unknown; platform behaviour supports limited inference** |

## Actor context propagation and parent selection

The Streams article gives a concise actor model. Phobos instruments actor-to-actor communication. Instrumented actors carry tracing context through normal message passing. The article distinguishes this model from Akka.Streams push-and-pull signalling. [Streams article: Why This Was Hard](https://petabridge.com/blog/akkadotnet-streams-opentelemetry-tracing/#why-this-was-hard)

The current Phobos API makes the carrier contents explicit:

- `IWithTrace.ActiveSpan` contains the prior `SpanContext`.
- `IWithTrace.Baggage` contains OpenTelemetry baggage.
- `IWithTrace.StartTimestamp` marks the start used for total processing latency.
- `SpanEnvelope.Message` contains the original actor message.

These members are **documented**. [IWithTrace API](https://phobos.petabridge.com/api/Phobos.Tracing.IWithTrace.html) [SpanEnvelope API](https://phobos.petabridge.com/api/Phobos.Tracing.SpanEnvelope.html)

The optimisation article discloses the `CreateActiveSpan` receive method used as the `2.3.1` baseline. Its parent rule is direct:

1. `context == null` calls `StartRootSpan`.
2. A non-null context calls `StartActiveSpan(... parentContext: context.Value ...)`.
3. Both branches use `SpanKind.Consumer`.
4. The root branch then makes the new span active with `Tracer.WithSpan(sp)`.

These points are **documented historical facts**. [Optimisation article: OpenTelemetry tracing optimisations](https://petabridge.com/blog/phobos-2.4-opentelemetry-optimizations/#opentelemetrytracing-optimizations)

OpenTelemetry `1.5.1` confirms the effect of these calls. `StartRootSpan` passes a default parent context. `StartActiveSpan` passes the supplied parent context to `ActivitySource.StartActivity`. `SpanKind.Consumer` maps to `ActivityKind.Consumer`. [OpenTelemetry `Tracer.cs`, lines 66–79](https://github.com/open-telemetry/opentelemetry-dotnet/blob/core-1.5.1/src/OpenTelemetry.Api/Trace/Tracer.cs#L66-L79) [parent overload, lines 129–176](https://github.com/open-telemetry/opentelemetry-dotnet/blob/core-1.5.1/src/OpenTelemetry.Api/Trace/Tracer.cs#L129-L176)

The method signature also contains `followFromActiveSpan = true`. The disclosed method body does not use that parameter. `UncompletedSpanEnvelope` exposes `FollowFromActiveSpan`, but its API does not define the selection rule. The handling of this flag is **unknown**. [Optimisation article](https://petabridge.com/blog/phobos-2.4-opentelemetry-optimizations/#opentelemetrytracing-optimizations) [UncompletedSpanEnvelope API](https://phobos.petabridge.com/api/Phobos.Tracing.UncompletedSpanEnvelope.html)

## Baggage

`SpanEnvelope` and `UncompletedSpanEnvelope` both accept and expose `Baggage`. This is **documented current API behaviour**. [SpanEnvelope API](https://phobos.petabridge.com/api/Phobos.Tracing.SpanEnvelope.html) [UncompletedSpanEnvelope API](https://phobos.petabridge.com/api/Phobos.Tracing.UncompletedSpanEnvelope.html)

The disclosed receive method executes `Baggage.Current = baggage` after span creation. This establishes receive-side baggage restoration in the historical implementation. [Optimisation article](https://petabridge.com/blog/phobos-2.4-opentelemetry-optimizations/#opentelemetrytracing-optimizations)

OpenTelemetry `1.5.1` stores current baggage in a runtime context slot. Its API treats `Baggage.Current` as ambient context. [OpenTelemetry `Baggage.cs`, lines 28–76](https://github.com/open-telemetry/opentelemetry-dotnet/blob/core-1.5.1/src/OpenTelemetry.Api/Baggage.cs#L28-L76)

The article also warns that calls such as `Baggage.ClearBaggage()` allocate structures. It recommends using baggage methods only when necessary. This statement concerns performance. It does not define Phobos cleanup semantics. [Optimisation article: Other Notable Performance Mentions](https://petabridge.com/blog/phobos-2.4-opentelemetry-optimizations/#other-notable-performance-mentions)

The following details remain **unknown**:

- when current Phobos restores the previous ambient baggage;
- whether local and remote paths use identical baggage encoding;
- how baggage behaves when execution-context flow is suppressed;
- whether detached tasks retain receiver baggage after the receive span ends.

## Sampling and filtering

Phobos filtering decides whether a message creates or joins a trace. `ITraceFilter.ShouldTraceMessage(message, alreadyInTrace)` receives the message and an active-trace indicator. A filter can accept selected root messages and accept subsequent messages only when `alreadyInTrace` is true. This is **documented**. [Phobos trace filtering: `ITraceFilter`](https://phobos.petabridge.com/articles/trace-filtering.html#itracefilter)

Disabling automatic receive spans does not disable propagation. Phobos still propagates active trace data through `IActorRef.Tell`. This is **documented**. [Phobos trace filtering: Manual Tracing](https://phobos.petabridge.com/articles/trace-filtering.html#manual-tracing)

OpenTelemetry sampling is a different mechanism. `ActivityListener.Sample` can suppress an activity, create a propagation-only activity, or request full data. [Microsoft .NET distributed tracing: Sampling](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/distributed-tracing-concepts#sampling)

The carried OpenTelemetry `SpanContext` contains trace ID, span ID, trace flags, remote-parent state, and trace state. Therefore, the carrier type can preserve the sampled flag. This is a **primary-source inference** about capability. [OpenTelemetry `SpanContext.cs`, lines 21–44](https://github.com/open-telemetry/opentelemetry-dotnet/blob/core-1.5.1/src/OpenTelemetry.Api/Trace/SpanContext.cs#L21-L44) [trace flags, lines 78–87](https://github.com/open-telemetry/opentelemetry-dotnet/blob/core-1.5.1/src/OpenTelemetry.Api/Trace/SpanContext.cs#L78-L87)

The exact Phobos order between `ITraceFilter`, envelope creation, and SDK sampling is **unknown**. The exact behaviour for unsampled parents is also **unknown**. The articles do not define tail sampling, exporter filtering, or suppression scopes.

## Root traces

The disclosed `CreateActiveSpan` method creates a root consumer span only when its nullable context is absent. It does not use `Activity.Current` as an implicit parent in that branch. This is **documented historical behaviour**. [Optimisation article](https://petabridge.com/blog/phobos-2.4-opentelemetry-optimizations/#opentelemetrytracing-optimizations)

Current filtering documentation shows how `alreadyInTrace == false` permits selected messages to start new traces. It also shows how a filter prevents unrelated messages from creating roots. [Phobos trace filtering](https://phobos.petabridge.com/articles/trace-filtering.html#itracefilter)

A send from ASP.NET Core or another instrumented component is not necessarily a root actor trace. If Phobos captures that active context, the receive span uses it as parent. The Streams article demonstrates one trace containing SignalR, Phobos actor messaging, a manual span, and Akka.Streams stages. This continuity is **documented as an observed example**. [Streams article: What It Looks Like in Production](https://petabridge.com/blog/akkadotnet-streams-opentelemetry-tracing/#what-it-looks-like-in-production)

The exact current test for an absent, default, invalid, suppressed, or unsampled context is **unknown**.

## Send timestamp, mailbox wait, and receive processing

The disclosed receive code accepts `long? startTimeUtcTicks`. When supplied, it creates a `DateTimeOffset` from those UTC ticks. It passes that value as the receive span's start time. The span is therefore created at receive time but backdated to send time. This is **documented historical behaviour**. [Optimisation article](https://petabridge.com/blog/phobos-2.4-opentelemetry-optimizations/#opentelemetrytracing-optimizations)

The carrier API names the related value `StartTimestamp`. Its description says the value marks the operation beginning for total processing latency. The API does not state its unit. [IWithTrace API](https://phobos.petabridge.com/api/Phobos.Tracing.IWithTrace.html) [SpanEnvelope API](https://phobos.petabridge.com/api/Phobos.Tracing.SpanEnvelope.html)

Current Phobos documentation defines the intended timeline:

1. Tracing starts when `IActorRef.Tell` is called.
2. The message then waits in transit or in the mailbox.
3. Message processing starts when the actor receives the message.
4. Processing ends when the actor receive method exits.

This is **documented**. [Phobos captured data: Latency Tracking](https://phobos.petabridge.com/articles/captured-data.html#latency-tracking)

The event encoding needs a qualification. The disclosed code adds `waiting` with the supplied start timestamp. It adds `message` when receive processing starts. OpenTelemetry events are timestamped points, not duration-bearing operations. [Optimisation article](https://petabridge.com/blog/phobos-2.4-opentelemetry-optimizations/#opentelemetrytracing-optimizations) [Microsoft tracing walkthrough: Add events](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/distributed-tracing-instrumentation-walkthroughs#optional-add-events)

Therefore, the public evidence supports these interval calculations:

- mailbox wait is the gap between the send timestamp and the processing-start timestamp;
- receive processing is the gap between processing start and span completion;
- end-to-end latency is the backdated span duration.

This interval interpretation is a **primary-source inference**. The exact current event timestamps remain **unknown**. The current documentation's phrase “duration of the waiting event” is not literal OpenTelemetry event semantics.

The disclosed value is UTC ticks. No examined source establishes a monotonic send timestamp. Clock behaviour for remote messages is **unknown**. A UTC timestamp can include clock skew between nodes.

## `Ask<T>` spans

Current Phobos documentation states that each `Ask<T>` creates:

- a sender-side `akka.actor.ask <ExpectedResponseType>` span;
- a receiver-side `akka.msg.recv <InputMessageType>` span;
- end-to-end duration data;
- timeout and exception data.

These are **documented facts**. [Phobos captured data: Events and Logs](https://phobos.petabridge.com/articles/captured-data.html#events-and-logs)

Ask tracing is on by default. It can use `ITraceFilter`. It can also be disabled with `phobos.tracing.trace-ask = off` or `SetTraceAsk(false)`. [Phobos trace filtering: `Ask<T>` Tracing](https://phobos.petabridge.com/articles/trace-filtering.html#ask-t-tracing)

Phobos `2.1` release notes state that ask tracing follows the active span. They also state that `2.1` improved input/output type separation and start/stop accuracy. [Phobos `2.1.0` release notes: Ask tracing improvements](https://phobos.petabridge.com/articles/releases/RELEASE_NOTES.html#210-january-16-2023)

The public sources do not establish these details:

- whether the receiver span is always a direct child of the ask span;
- the ask span's `ActivityKind`;
- cancellation status mapping;
- wrong-response-type status mapping;
- the exact point where the ask span ends relative to reply delivery.

## Awaited and detached asynchronous work

Phobos release notes state that a receive trace continues across `await` until `ReceiveAsync` exits. They also state that receive latency includes awaits in `ReceiveAsync`. These are **documented historical behaviours**. [Phobos `1.3.0` release notes](https://phobos.petabridge.com/articles/releases/RELEASE_NOTES.html#130-november-18th-2021) [Phobos `1.3.1` release notes](https://phobos.petabridge.com/articles/releases/RELEASE_NOTES.html#131-december-9th-2021)

Current Akka.NET source supports that boundary. `ReceiveAsync` sends the returned task through `ActorTaskScheduler`. The actor remains suspended until that task completes. The scheduler exposes completion hooks for observability plugins such as Phobos. [Akka.NET `ReceiveActor.cs`, lines 112–133](https://github.com/akkadotnet/akka.net/blob/21270dd3b315fc30528577abcd63ec042f05b261/src/core/Akka/Actor/ReceiveActor.cs#L112-L133) [Akka.NET `ActorTaskScheduler.cs`, lines 39–56](https://github.com/akkadotnet/akka.net/blob/21270dd3b315fc30528577abcd63ec042f05b261/src/core/Akka/Dispatch/ActorTaskScheduler.cs#L39-L56) [task completion, lines 153–192](https://github.com/akkadotnet/akka.net/blob/21270dd3b315fc30528577abcd63ec042f05b261/src/core/Akka/Dispatch/ActorTaskScheduler.cs#L153-L192)

A fire-and-forget task is not part of the task returned by `ReceiveAsync`. Therefore, it is outside the actor receive lifetime after the returned task completes. This is a **primary-source inference**.

`Activity.Current` flows across ordinary asynchronous calls. The CLR also transfers `ExecutionContext` across runtime-defined asynchronous points. A detached task can consequently inherit an activity when code creates it inside a receive. [Microsoft `Activity.Current`](https://learn.microsoft.com/en-us/dotnet/api/system.diagnostics.activity.current) [Microsoft `ExecutionContext`](https://learn.microsoft.com/en-us/dotnet/api/system.threading.executioncontext)

That platform behaviour does not prove Phobos semantics for detached work. The following details are **unknown**:

- whether the detached task observes the receive activity before or after Phobos stops it;
- whether Phobos restores or clears `Activity.Current` and baggage in the detached execution context;
- whether child activities created after receive completion remain correlated;
- how `ExecutionContext.SuppressFlow`, unsafe thread-pool APIs, `PipeTo`, and custom schedulers change the result.

Application code must create an explicit activity or pass an explicit context when detached work requires a defined lifetime. The examined Phobos sources do not provide a detached-work contract.

## Akka.Streams article: limits of its actor evidence

The Streams article establishes that actor-envelope propagation cannot produce useful stream-stage traces by itself. Naive instrumentation of stream implementation actors produced very large traces. Akka.NET therefore propagates per-element context through `GraphInterpreter`. [Streams article: Why This Was Hard](https://petabridge.com/blog/akkadotnet-streams-opentelemetry-tracing/#why-this-was-hard) [Streams article: The Solution](https://petabridge.com/blog/akkadotnet-streams-opentelemetry-tracing/#the-solution-trace-context-through-the-graphinterpreter)

Official Akka.NET documentation and source confirm the stream-specific model:

- external ingress captures the producer's `ActivityContext`;
- each stage creates an `Activity` with the carried context as parent;
- fan-in uses the first context as parent and additional contexts as links;
- async stage boundaries retain the carried context;
- background streams without producer context emit no stage spans.

[Akka.NET stream tracing documentation](https://getakka.net/articles/streams/stream-tracing.html) [Akka.NET `StreamsDiagnostics.cs`](https://github.com/akkadotnet/akka.net/blob/21270dd3b315fc30528577abcd63ec042f05b261/src/core/Akka.Streams/Implementation/StreamsDiagnostics.cs) [Akka.NET `GraphInterpreter.cs`, lines 943–984](https://github.com/akkadotnet/akka.net/blob/21270dd3b315fc30528577abcd63ec042f05b261/src/core/Akka.Streams/Implementation/Fusing/GraphInterpreter.cs#L943-L984)

These stream facts do not change Phobos actor receive-parent rules. They establish a separate context carrier after work enters an Akka.Streams graph.

## Corrections to `phobos-observability-architecture.md`

The following corrections apply to [the existing architecture report](./phobos-observability-architecture.md).

1. **Change the historical receive `ActivityKind` from unknown to `Consumer`.** The current kind remains unverified. The disclosed `2.3.1` method passes `SpanKind.Consumer`, and OpenTelemetry maps it to `ActivityKind.Consumer`. [Phobos optimisation article](https://petabridge.com/blog/phobos-2.4-opentelemetry-optimizations/#opentelemetrytracing-optimizations) [OpenTelemetry mapping](https://github.com/open-telemetry/opentelemetry-dotnet/blob/core-1.5.1/src/OpenTelemetry.Api/Trace/Tracer.cs#L145-L156)

2. **Replace the send-time ambiguity with a versioned fact.** In the disclosed implementation, Phobos creates the receive span at receive time and backdates its start to the send time. Current documentation still defines tracing from `Tell` to receive exit. The exact current code remains private. [Phobos optimisation article](https://petabridge.com/blog/phobos-2.4-opentelemetry-optimizations/#opentelemetrytracing-optimizations) [Latency Tracking](https://phobos.petabridge.com/articles/captured-data.html#latency-tracking)

3. **Remove “monotonic” from the inferred propagation sequence.** The disclosed parameter is `startTimeUtcTicks`, and the code constructs `DateTimeOffset`. The carrier API does not state a monotonic unit. [Phobos optimisation article](https://petabridge.com/blog/phobos-2.4-opentelemetry-optimizations/#opentelemetrytracing-optimizations) [IWithTrace API](https://phobos.petabridge.com/api/Phobos.Tracing.IWithTrace.html)

4. **Change baggage from wholly unknown to partly documented.** Envelopes carry baggage. The disclosed receive code restores it through `Baggage.Current`. Cleanup, suppression, and current remote encoding remain unknown. [SpanEnvelope API](https://phobos.petabridge.com/api/Phobos.Tracing.SpanEnvelope.html) [Phobos optimisation article](https://petabridge.com/blog/phobos-2.4-opentelemetry-optimizations/#opentelemetrytracing-optimizations)

5. **Qualify mailbox and processing “intervals”.** The trace can represent both intervals. Standard OpenTelemetry events do not have duration. The historical code uses event timestamps within one backdated receive span. [Latency Tracking](https://phobos.petabridge.com/articles/captured-data.html#latency-tracking) [Microsoft event semantics](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/distributed-tracing-instrumentation-walkthroughs#optional-add-events)

6. **Change receive-parent selection from inference to a versioned documented fact.** Historical code selects the supplied carrier context as parent. It creates a root when the nullable context is absent. Current edge cases remain unknown. [Phobos optimisation article](https://petabridge.com/blog/phobos-2.4-opentelemetry-optimizations/#opentelemetrytracing-optimizations)

7. **Split sampling from filtering.** `ITraceFilter` controls Phobos message admission. OpenTelemetry listeners and samplers control activity recording. `SpanContext` can carry trace flags. The exact Phobos order and unsampled-parent fast path remain unknown. [Phobos trace filtering](https://phobos.petabridge.com/articles/trace-filtering.html#itracefilter) [Microsoft sampling](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/distributed-tracing-concepts#sampling) [OpenTelemetry trace flags](https://github.com/open-telemetry/opentelemetry-dotnet/blob/core-1.5.1/src/OpenTelemetry.Api/Trace/SpanContext.cs#L78-L87)

8. **Add the awaited-versus-detached boundary.** Awaited `ReceiveAsync` work remains in the receive lifetime. Fire-and-forget work has no documented Phobos lifetime contract. [Phobos `1.3.0` release notes](https://phobos.petabridge.com/articles/releases/RELEASE_NOTES.html#130-november-18th-2021) [Akka.NET `ReceiveAsync`](https://github.com/akkadotnet/akka.net/blob/21270dd3b315fc30528577abcd63ec042f05b261/src/core/Akka/Actor/ReceiveActor.cs#L112-L133)

## Remaining unknowns

Public sources do not establish:

1. current Phobos source parity with the disclosed `2.3.1` parent and timestamp code;
2. current handling of `FollowFromActiveSpan`;
3. current baggage restoration and cleanup scope;
4. filter-versus-sampler execution order;
5. behaviour for invalid, suppressed, or unsampled parent contexts;
6. exact current event timestamps and operation names;
7. cross-node clock-skew handling for backdated spans;
8. exact `Ask<T>` parent, kind, cancellation, and wrong-type rules;
9. detached-task activity and baggage cleanup;
10. current local-versus-remote envelope selection.
