# Phobos observability architecture

## Scope and evidence rules

This report records the public Phobos architecture on 28 July 2026.

Phobos source code is proprietary. Therefore, this report separates four evidence levels:

- **Documented**: an official Phobos document or API reference states the behaviour.
- **Akka.NET source**: official Akka.NET source exposes the integration point.
- **Inferred**: public Phobos evidence and Akka.NET source support one likely implementation.
- **Unknown**: no allowed primary source supplies the implementation detail.

The current documentation has a version mismatch. The release notes end at Phobos `2.10.4`. The current package pages expose `2.12.0`. The logging migration page describes Phobos `2.11.0` and later. [Release notes](https://phobos.petabridge.com/articles/releases/RELEASE_NOTES.html) [Phobos.Actor 2.12.0 metadata](https://sdkbin.com/publisher/petabridge/product/phobos/packages/phobos.actor/versions/2.12.0) [logging migration](https://phobos.petabridge.com/articles/log-trace-correlation.html#requirements)

The old 1.x-to-2.x migration page now redirects to the configuration page. The linked 2.x-to-2.3 page returns `404`. This report cannot recover the removed instructions from an allowed primary source. [1.x migration redirect](https://phobos.petabridge.com/articles/setup/upgrading-phobos-1.0-to-2.0.html) [removed 2.3 migration page](https://phobos.petabridge.com/articles/setup/upgrading-phobos-2.x-to-2.3.html) [2.3 release entry](https://phobos.petabridge.com/articles/releases/RELEASE_NOTES.html#230-april-27-2023)

## Result

Phobos does not require an actor `ActivitySource` from Akka.NET core. Phobos installs its own `ActivitySource` and `Meter`. It then replaces the selected Akka.NET `IActorRefProvider` with a Phobos provider. [Phobos overview](https://phobos.petabridge.com/articles/index.html#how-it-works) [source name API](https://phobos.petabridge.com/api/Phobos.Tracing.ActorTracing.html#Phobos_Tracing_ActorTracing_PhobosActivitySourceName) [provider API](https://phobos.petabridge.com/api/Phobos.Actor.PhobosActorRefProvider.html)

The Phobos provider wraps the normal local, remote, or cluster provider. It overrides actor creation and `Ask<T>` future-reference creation. This position lets Phobos substitute instrumented actor references and actor cells before actor code runs. [wrapped provider API](https://phobos.petabridge.com/api/Phobos.Actor.Impl.WrappedActorRefProvider.html) [local provider API](https://phobos.petabridge.com/api/Phobos.Actor.PhobosActorRefProvider.html#Phobos_Actor_PhobosActorRefProvider_ActorOf_Akka_Actor_Internal_ActorSystemImpl_Akka_Actor_Props_Akka_Actor_IInternalActorRef_Akka_Actor_ActorPath_System_Boolean_Akka_Actor_Deploy_System_Boolean_System_Boolean_) [future-reference API](https://phobos.petabridge.com/api/Phobos.Actor.PhobosActorRefProvider.html#Phobos_Actor_PhobosActorRefProvider_CreateFutureRef__1_System_Threading_Tasks_TaskCompletionSource___0__)

Phobos does not require changes to user actor classes. The provider changes the runtime objects around each actor. The official quick-start describes this as zero actor code changes. [quick-start](https://phobos.petabridge.com/articles/quickstart.html#what-you-get) [actor instrumentation concepts](https://phobos.petabridge.com/articles/actor/index.html)

No allowed primary source documents IL weaving, a CLR profiler, native hooks, method detours, or runtime patching. The documented provider, actor-cell, envelope, serializer, EventStream, and extension mechanisms are sufficient. Proprietary source prevents a categorical proof that no undisclosed hook exists.

## Package topology

The current `2.12.0` dependency graph is:

```text
Phobos.Hosting
└── Phobos.Actor.Cluster
    └── Phobos.Actor.Remote
        └── Phobos.Actor
            ├── Phobos.Tracing
            └── Phobos.Monitoring
```

| Package | Public role | Current direct dependencies relevant to this report |
|---|---|---|
| `Phobos.Hosting` | Akka.Hosting activation | `Phobos.Actor.Cluster`, `Akka.Cluster.Hosting` |
| `Phobos.Actor.Cluster` | Cluster and sharding provider | `Phobos.Actor.Remote`, `Akka.Cluster.Sharding` |
| `Phobos.Actor.Remote` | Remote provider | `Phobos.Actor` |
| `Phobos.Actor` | Core actor-reference and actor-cell instrumentation | `Phobos.Tracing`, `Phobos.Monitoring`, `Akka.Cluster`, `Akka.Persistence`, `Phobos.Actor.Common` |
| `Phobos.Tracing` | Trace source, carriers, and remote serializer | `Akka`, `OpenTelemetry`, `Google.Protobuf`, `Phobos.Actor.Common` |
| `Phobos.Monitoring` | Metric instruments | `Akka`, `OpenTelemetry`, `Phobos.Actor.Common` |

The package pages supply these dependency groups for both `net8.0` and `netstandard2.0`. [Hosting metadata](https://sdkbin.com/publisher/petabridge/product/phobos/packages/phobos.hosting/versions/2.12.0) [Cluster metadata](https://sdkbin.com/publisher/petabridge/product/phobos/packages/phobos.actor.cluster/versions/2.12.0) [Remote metadata](https://sdkbin.com/publisher/petabridge/product/phobos/packages/phobos.actor.remote/versions/2.12.0) [Actor metadata](https://sdkbin.com/publisher/petabridge/product/phobos/packages/phobos.actor/versions/2.12.0) [Tracing metadata](https://sdkbin.com/publisher/petabridge/product/phobos/packages/phobos.tracing/versions/2.12.0) [Monitoring metadata](https://sdkbin.com/publisher/petabridge/product/phobos/packages/phobos.monitoring/versions/2.12.0)

`Phobos.TestKit` supplies testing support. It is not in the production path above. The installation guide lists it as a supporting package. [installation package table](https://phobos.petabridge.com/articles/installation.html#available-phobos-packages)

## Activation and configuration injection

Phobos has two independent activation steps.

1. `AddPhobosInstrumentation()` subscribes the OpenTelemetry SDK to the Phobos trace source or meter.
2. `WithPhobos(...)` or `WithActorRefProvider(PhobosProviderSelection.*)` installs the Phobos actor provider.

The first step connects signals to configured SDK providers. It does not insert actor instrumentation. The second step inserts actor instrumentation. Both steps are present in the official ASP.NET Core and Akka.Hosting example. [configuration example](https://phobos.petabridge.com/articles/configuration.html#use-phoboshosting) [OpenTelemetry extension API](https://phobos.petabridge.com/api/Phobos.Actor.OpenTelemetryConfig.html)

Without Akka.Hosting, `PhobosSetup` adds strongly typed Phobos settings to `ActorSystemSetup`. `BootstrapSetup.WithActorRefProvider` selects the local, remote, or cluster Phobos provider. [non-hosted setup](https://phobos.petabridge.com/articles/configuration.html#modern-approach-phobossetup-with-phobosconfigbuilder) [PhobosSetup API](https://phobos.petabridge.com/api/Phobos.Actor.PhobosSetup.html) [provider selection API](https://phobos.petabridge.com/api/Phobos.Actor.Configuration.PhobosProviderSelection.html)

Akka.NET reads provider selection from `BootstrapSetup` before HOCON. It validates the selected type as an `IActorRefProvider`. It then creates that provider through its required constructor. [Akka.NET settings](https://github.com/akkadotnet/akka.net/blob/2f057e49852313996cc196000a917b1cbaf67588/src/core/Akka/Actor/Settings.cs#L87-L104) [provider construction](https://github.com/akkadotnet/akka.net/blob/2f057e49852313996cc196000a917b1cbaf67588/src/core/Akka/Actor/Internal/ActorSystemImpl.cs#L443-L453)

Phobos also loads standalone `phobos.tracing` and `phobos.monitoring` HOCON sections. Per-actor overrides use `akka.actor.deployment.<path>.phobos`. `Props.WithInstrumentation(...)` supplies equivalent per-actor settings. [HOCON reference](https://phobos.petabridge.com/articles/configuration.html#phobos-hocon-reference) [deployment and Props configuration](https://phobos.petabridge.com/articles/configuration.html#configuring-individual-actors-via-hocon-and-props)

**Inferred:** the provider receives `Props` and `Deploy` during `ActorOf`. It can merge global, deployment, inherited, and `Props` settings before constructing the instrumented cell. Release notes confirm that `PhobosActorCell` has settings and that HOCON can override `Props` settings. [provider `ActorOf`](https://phobos.petabridge.com/api/Phobos.Actor.PhobosActorRefProvider.html#Phobos_Actor_PhobosActorRefProvider_ActorOf_Akka_Actor_Internal_ActorSystemImpl_Akka_Actor_Props_Akka_Actor_IInternalActorRef_Akka_Actor_ActorPath_System_Boolean_Akka_Actor_Deploy_System_Boolean_System_Boolean_) [2.8.0 cell-settings fix](https://phobos.petabridge.com/articles/releases/RELEASE_NOTES.html#280-january-15th-2025) [2.6.2 merge rules](https://phobos.petabridge.com/articles/releases/RELEASE_NOTES.html#262-december-20th-2024)

Phobos.Hosting also enables `akka.actor.telemetry.enabled`. Akka.NET then publishes actor start, stop, and restart events. Phobos uses these events for accurate live-actor metrics. [metric requirement](https://phobos.petabridge.com/articles/captured-data.html#actor-lifecycle-metrics) [Phobos 2.1 release note](https://phobos.petabridge.com/articles/releases/RELEASE_NOTES.html#210-january-16-2023) [Akka.NET setting](https://github.com/akkadotnet/akka.net/blob/2f057e49852313996cc196000a917b1cbaf67588/src/core/Akka/Actor/Settings.cs#L110-L114)

## Actor-reference and ActorCell mechanism

### What the public API proves

`WrappedActorRefProvider` implements `IActorRefProvider` and holds an `Underlying` provider. `PhobosActorRefProvider` derives from it. The remote and cluster providers extend that same hierarchy. [wrapped provider](https://phobos.petabridge.com/api/Phobos.Actor.Impl.WrappedActorRefProvider.html) [remote provider](https://phobos.petabridge.com/api/Phobos.Actor.Remote.PhobosRemoteActorRefProvider.html) [cluster provider](https://phobos.petabridge.com/api/Phobos.Actor.Cluster.PhobosClusterActorRefProvider.html)

Each provider overrides `ActorOf`. `PhobosActorRefProvider` also overrides `CreateFutureRef<T>`. Akka.NET calls `CreateFutureRef<T>` and `DeliverAsk` for every `Ask<T>`. Phobos can therefore create sender-side ask spans without changing `Ask<T>` callers. [Phobos future-reference override](https://phobos.petabridge.com/api/Phobos.Actor.PhobosActorRefProvider.html#Phobos_Actor_PhobosActorRefProvider_CreateFutureRef__1_System_Threading_Tasks_TaskCompletionSource___0__) [Akka.NET Ask path](https://github.com/akkadotnet/akka.net/blob/2f057e49852313996cc196000a917b1cbaf67588/src/core/Akka/Actor/Futures.cs#L120-L169)

The release notes name a `PhobosActorCell`. They also describe fixes for cell settings, stashing, asynchronous receives, lifecycle spans, routers, and remote deployment. [cell-settings fix](https://phobos.petabridge.com/articles/releases/RELEASE_NOTES.html#280-january-15th-2025) [stash fix](https://phobos.petabridge.com/articles/releases/RELEASE_NOTES.html#290-august-12th-2025) [asynchronous receive support](https://phobos.petabridge.com/articles/releases/RELEASE_NOTES.html#130-november-18th-2021)

### Likely concrete construction path

This subsection is **inferred**.

Akka.NET's default provider creates `LocalActorRef` instances. `LocalActorRef` creates its cell through the protected virtual `NewActorCell` method. Its `TellInternal` method sends the message into that cell. [default provider creation](https://github.com/akkadotnet/akka.net/blob/2f057e49852313996cc196000a917b1cbaf67588/src/core/Akka/Actor/ActorRefProvider.cs#L542-L585) [cell factory](https://github.com/akkadotnet/akka.net/blob/2f057e49852313996cc196000a917b1cbaf67588/src/core/Akka/Actor/LocalActorRef.cs#L65-L93) [send method](https://github.com/akkadotnet/akka.net/blob/2f057e49852313996cc196000a917b1cbaf67588/src/core/Akka/Actor/LocalActorRef.cs#L190-L205)

Akka.NET's `ActorCell.ReceiveMessage` is protected and virtual. It surrounds the actor's `AroundReceive` call. Lifecycle event factories are also virtual. Their comments explicitly reference a Phobos issue. [receive method](https://github.com/akkadotnet/akka.net/blob/2f057e49852313996cc196000a917b1cbaf67588/src/core/Akka/Actor/ActorCell.DefaultMessages.cs#L187-L204) [lifecycle factories](https://github.com/akkadotnet/akka.net/blob/2f057e49852313996cc196000a917b1cbaf67588/src/core/Akka/Actor/ActorCell.DefaultMessages.cs#L450-L465)

The likely path is:

1. The Phobos provider creates proprietary local or repointable actor references.
2. Those references intercept `TellInternal` and construct trace carriers.
3. Their cell factory creates `PhobosActorCell`.
4. `PhobosActorCell` overrides receive and lifecycle hooks.
5. The overrides unwrap carriers, set context, record signals, and call Akka.NET behaviour.

The public sources do not expose the proprietary reference classes. They also do not expose the exact overridden methods. Therefore, this class-level sequence remains an inference.

## Trace propagation and span creation

### Documented send and receive behaviour

Phobos propagates active trace data through `IActorRef.Tell`. This propagation continues when automatic receive-span creation is disabled. [manual tracing](https://phobos.petabridge.com/articles/trace-filtering.html#manual-tracing) [per-actor manual mode](https://phobos.petabridge.com/articles/trace-filtering.html#disabling-automatic-tracing-for-specific-actors)

`IWithTrace` extends Akka.NET `IWrappedMessage`. It carries the prior `SpanContext`, baggage, an original message, and a start timestamp. `SpanEnvelope` is the concrete serialisable carrier. `UncompletedSpanEnvelope` can also hold an active span for later completion. [IWithTrace API](https://phobos.petabridge.com/api/Phobos.Tracing.IWithTrace.html) [SpanEnvelope API](https://phobos.petabridge.com/api/Phobos.Tracing.SpanEnvelope.html) [UncompletedSpanEnvelope API](https://phobos.petabridge.com/api/Phobos.Tracing.UncompletedSpanEnvelope.html)

Phobos registers `TraceEnvelopeSerializer` for `IWithTrace` carriers. The serializer preserves the carrier across Akka.Remote. The current documentation states that this registration is automatic. [serializer API](https://phobos.petabridge.com/api/Phobos.Tracing.Serialization.TraceEnvelopeSerializer.html) [network tracing](https://phobos.petabridge.com/articles/captured-data.html#tracing-over-the-network)

Phobos starts an automatic receive span when an enabled actor processes an accepted message. A propagated context becomes its parent. A message without a parent can start a new trace when filtering permits it. [trace concepts](https://phobos.petabridge.com/articles/tracing/index.html#actor-tracing) [current trace data](https://phobos.petabridge.com/articles/captured-data.html#trace-data) [ITraceFilter](https://phobos.petabridge.com/articles/trace-filtering.html#itracefilter)

ASP.NET Core needs no Phobos-specific transport. ASP.NET Core instrumentation creates an active request context. A subsequent actor send gives Phobos a context to carry into the mailbox. The official sample combines `AddAspNetCoreInstrumentation()` and `AddPhobosInstrumentation()` for this reason. [ASP.NET Core sample](https://phobos.petabridge.com/articles/quickstart.html#adding-phobos-to-your-own-application) [OpenTelemetry manual instrumentation](https://opentelemetry.io/docs/languages/dotnet/instrumentation/)

### Span contents

Phobos uses source name `Phobos`. OpenTelemetry subscribers can use `AddPhobosInstrumentation()` or subscribe to that source directly. The meter uses the same source name in the official non-hosted example. [source constant](https://phobos.petabridge.com/api/Phobos.Tracing.ActorTracing.html#Phobos_Tracing_ActorTracing_PhobosActivitySourceName) [non-hosted subscription](https://phobos.petabridge.com/articles/index.html#using-bootstrapsetup-and-your-actorsystem)

Automatic actor spans include actor path, actor type, message type, and sender path. They can include message `ToString()` output, actor logs, failures, stash events, and lifecycle events. [captured trace fields](https://phobos.petabridge.com/articles/captured-data.html#data-included-in-actor-message-traces) [other trace events](https://phobos.petabridge.com/articles/captured-data.html#other-actor-events-captured-during-tracing)

Phobos records mailbox waiting and message-processing intervals. The documented timing starts at `IActorRef.Tell`. The receive operation ends after actor message processing exits. OpenTelemetry events are timestamped points. They do not contain durations. The two intervals therefore require differences between the send, processing-start, and completion timestamps. [latency tracking](https://phobos.petabridge.com/articles/captured-data.html#latency-tracking) [OpenTelemetry event semantics](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/distributed-tracing-instrumentation-walkthroughs#optional-add-events)

The Phobos `2.4.0` optimisation article discloses its `2.3.1` baseline receive method. That method creates a root `Consumer` span when no context exists. It otherwise uses the supplied context as the explicit parent of a `Consumer` span. It restores baggage through `Baggage.Current`. It creates the span at receive time and backdates the start to supplied UTC send-time ticks. These are historical facts. Current Phobos source remains proprietary. [Phobos tracing optimisation](https://petabridge.com/blog/phobos-2.4-opentelemetry-optimizations/#opentelemetrytracing-optimizations)

`Ask<T>` adds a sender-side `akka.actor.ask <ExpectedResponseType>` span and a receiver-side message span. It records duration, timeout, and exception information. [Ask trace data](https://phobos.petabridge.com/articles/captured-data.html#events-and-logs) [Ask filtering](https://phobos.petabridge.com/articles/trace-filtering.html#askt-tracing)

The documentation uses both `akka.actor.recv` and `akka.msg.recv` for receive operation names. The exact current operation name is therefore unknown. The exact current `ActivityKind`, status mapping, backdating implementation, and local carrier selection are also unknown.

### Likely propagation sequence

This sequence is **inferred** from the carrier APIs and Akka.NET hooks:

1. A Phobos actor reference observes the current Phobos span or `Activity.Current` at `Tell`.
2. It stores context, baggage, and a start timestamp in an `IWithTrace` wrapper. The historical receive code accepts UTC send-time ticks. The current carrier API does not specify the timestamp unit.
3. A local send can carry an unfinished in-process span.
4. A remote send serialises the context-only `SpanEnvelope`.
5. `PhobosActorCell` unwraps the original message before actor dispatch.
6. It applies filtering and creates or resumes the receive span. Historical code uses the supplied context as parent or creates a root when no context exists.
7. It keeps that span active while awaited actor work runs.
8. Actor-to-actor sends capture that active context.
9. Completion records processing duration and failure state.

The proprietary source is required to verify steps 1, 3, 6, and 9 for the current release. Release notes confirm that awaited `ReceiveAsync` work remains in the receive lifetime. Detached work has no documented lifetime contract. [asynchronous receive support](https://phobos.petabridge.com/articles/releases/RELEASE_NOTES.html#130-november-18th-2021)

## Metrics collection

Phobos emits standard OpenTelemetry metrics through a `System.Diagnostics.Metrics.Meter`. `ActorMonitoring` exposes the actor-system meter through an Akka.NET extension. [monitor API](https://phobos.petabridge.com/api/Phobos.Monitoring.ActorMonitoring.html) [meter subscription API](https://phobos.petabridge.com/api/Phobos.Actor.OpenTelemetryConfig.html#Phobos_Actor_OpenTelemetryConfig_AddPhobosInstrumentation_OpenTelemetry_Metrics_MeterProviderBuilder_)

| Signal | Documented instrument | Documented input or likely hook | Confidence |
|---|---|---|---|
| Processed messages | `akka.messages.recv` counter | Actor receive completion | Documented outcome; inferred hook |
| End-to-end latency | `akka.messages.latency` histogram | Send timestamp through receive completion | Documented outcome; inferred hook |
| Mailbox depth | `akka.actor.mailbox.depth` gauge | Instrumented mailbox or cell queue depth | Documented outcome; exact hook unknown |
| Actor lifecycle | created, stopped, live, and restart instruments | Akka actor telemetry events | Documented |
| Dead letters and unhandled messages | counters | Akka.NET EventStream | Documented |
| Log volume | `akka.logs` counter | Akka.NET EventStream log events | Documented |
| Cluster membership | member and reachability gauges | Akka.Cluster state or events | Documented outcome; exact hook unknown |
| Cluster sharding | shard and entity gauges | `ShardRegion` state | Documented outcome; exact hook unknown |

The current names, types, and dimensions are in the captured-data tables. [message metrics](https://phobos.petabridge.com/articles/captured-data.html#message-processing-metrics) [lifecycle metrics](https://phobos.petabridge.com/articles/captured-data.html#actor-lifecycle-metrics) [logging metrics](https://phobos.petabridge.com/articles/captured-data.html#logging-metrics) [cluster metrics](https://phobos.petabridge.com/articles/captured-data.html#cluster-and-sharding-metrics)

`monitor-eventstream` counts log events, dead letters, and unhandled messages. Akka actor telemetry supplies accurate live-actor counts. [monitoring HOCON](https://phobos.petabridge.com/articles/configuration.html#phobos-hocon-reference) [live-actor implementation note](https://phobos.petabridge.com/articles/releases/RELEASE_NOTES.html#210-january-16-2023)

Phobos records actor, node, class, and cluster dimensions. Current metric dimensions include actor paths for selected instruments. OpenTelemetry views can drop unwanted metric streams. [metric dimensions](https://phobos.petabridge.com/articles/monitoring/index.html#global-node-specific-class-specific-and-actor-specific-metrics) [view filtering](https://phobos.petabridge.com/articles/trace-filtering.html#filtering-metrics)

The proprietary source is required to verify aggregation state, observable-gauge callbacks, mailbox reads, cluster subscriptions, and sharding polling frequency.

## Logging correlation

Phobos has two logging designs.

Before Phobos `2.11.0`, `AppendLogsToTrace` subscribed to the Akka.NET EventStream. It appended formatted logs as span events. It lost structured properties and duplicated logs when OpenTelemetry logging was also active. The feature is deprecated and now defaults to off. [migration rationale](https://phobos.petabridge.com/articles/log-trace-correlation.html#migrating-from-appendlogstotrace)

The current design uses `LoggerFactoryLogger` and `AddAkkaTraceCorrelation()` from Akka.Hosting. These components are Akka.Hosting features, not proprietary actor hooks. [current setup](https://phobos.petabridge.com/articles/log-trace-correlation.html#setup) [Akka.Hosting extension source](https://github.com/akkadotnet/Akka.Hosting/blob/e8badf4f7da0da7dad1a2a51f24e340c67388151/src/Akka.Hosting/AkkaOpenTelemetryExtensions.cs#L15-L53)

Akka.NET captures `Activity.Current.Context` when it creates each `LogEvent`. `LoggerFactoryLogger` copies that context and structured properties into Microsoft.Extensions.Logging state. [Akka.NET log capture](https://github.com/akkadotnet/akka.net/blob/2f057e49852313996cc196000a917b1cbaf67588/src/core/Akka/Event/LogEvent.cs#L42-L87) [logger bridge](https://github.com/akkadotnet/Akka.Hosting/blob/e8badf4f7da0da7dad1a2a51f24e340c67388151/src/Akka.Hosting/Logging/LoggerFactoryLogger.cs#L63-L101)

`AkkaTraceContextProcessor` reads `Akka.TraceId`, `Akka.SpanId`, and trace flags. It sets the corresponding `LogRecord` fields before export. It uses reflection because those setters are internal. A reflection failure leaves the attributes but does not set the fields. [processor extraction](https://github.com/akkadotnet/Akka.Hosting/blob/e8badf4f7da0da7dad1a2a51f24e340c67388151/src/Akka.Hosting/Logging/AkkaTraceContextProcessor.cs#L31-L75) [reflection path](https://github.com/akkadotnet/Akka.Hosting/blob/e8badf4f7da0da7dad1a2a51f24e340c67388151/src/Akka.Hosting/Logging/AkkaTraceContextProcessor.cs#L112-L132)

Phobos contributes correlation by keeping its receive activity active during actor code. Akka.NET and Akka.Hosting perform the current log-record capture and transfer.

## Modification and extension-point classification

| Question | Finding | Evidence level |
|---|---|---|
| Does Phobos modify user actor classes? | No actor inheritance or actor code change is required. | Documented |
| Does Phobos replace the actor provider? | Yes. It selects a Phobos `IActorRefProvider`. | Documented |
| Does it discard the normal provider? | No. `WrappedActorRefProvider` retains an underlying provider. | Documented |
| Does it integrate with ActorCell? | Yes. Release notes name `PhobosActorCell`. The exact subclass code is private. | Documented name; inferred implementation |
| Does it use Akka.NET extension points? | Yes. Provider selection, actor references, virtual cell hooks, Setup, extensions, `Props`, `Deploy`, EventStream, actor telemetry, serializers, and `IWrappedMessage` are visible. | Documented and Akka.NET source |
| Does it use IL or runtime hooks? | No such hook is documented. The public managed extension points are sufficient. | No evidence; categorical absence unknown |
| Does it replace Akka.NET's actor instances? | No evidence supports replacement. The runtime wrapper surrounds normal actor behaviour. | Inferred |

## What Hollywood can replicate

Hollywood is local-only. It owns `ActorCell`, actor references, `Envelope`, `Ask<T>`, failures, and lifecycle. It does not need Phobos' provider replacement. [Hollywood architecture](../../ACTOR_ARCHITECTURE.md#architectural-overview)

The accepted Hollywood design currently excludes `ActivitySource`, `Meter`, trace propagation, and OpenTelemetry. Its `Envelope` contains only message and sender. A separate package cannot observe send, receive, mailbox, restart, or unhandled boundaries through the current public API. [Hollywood observability boundary](../../ACTOR_ARCHITECTURE.md#observability) [Hollywood package rules](../../ACTOR_ARCHITECTURE.md#packages-and-dependencies)

### Replicable with no Hollywood core change

A separate `Hollywood.Monitoring` package can only:

- use the existing `onFailure` callback;
- adapt failures to `ILogger` or OpenTelemetry logs;
- observe application logs that already contain an active `Activity`;
- configure exporters for application-created sources.

It cannot create correct automatic actor receive spans. It also cannot propagate context across the mailbox. It cannot collect receive, latency, mailbox, live-actor, or unhandled metrics.

### Minimum core seam for a separate package

Hollywood can replicate the useful local subset with one internal instrumentation seam.

1. Add one opaque instrumentation token to `Envelope`.
2. Let the local actor reference capture that token at `Tell`.
3. Let `ActorCell` open and close one receive scope around the awaited behaviour.
4. Report lifecycle, failure, unhandled, and mailbox observations through the same seam.
5. Let the ask reply reference report completion, cancellation, and wrong-type failures.
6. Keep the seam internal and grant `Hollywood.Monitoring` friend access.

`Hollywood.Monitoring` can then own one `ActivitySource`, one `Meter`, filtering, and Hosting registration. `Hollywood` keeps no OpenTelemetry package dependency. OpenTelemetry officially recommends that libraries produce traces with `System.Diagnostics.ActivitySource`; the application owns SDK initialisation and exporters. [OpenTelemetry .NET instrumentation](https://opentelemetry.io/docs/languages/dotnet/instrumentation/#setting-up-an-activitysource)

The minimum trace flow is:

```text
Tell: Activity.Current.Context -> opaque Envelope token
ActorCell: token -> receive Activity -> awaited behaviour -> stop Activity
Nested Tell: receive Activity.Current.Context -> next Envelope token
```

Hollywood can replicate these local signals:

- one receive activity for each accepted message;
- explicit parent context from the envelope;
- actor type, actor name, message type, and sender name on traces;
- error status and exception details for message failures;
- processed, failed, restarted, stopped, and unhandled counters;
- receive duration and mailbox waiting duration histograms;
- live actor and mailbox depth observable gauges;
- one `Ask<T>` activity that ends on response, cancellation, or type failure;
- ASP.NET Core-to-actor correlation through `Activity.Current`;
- standard `ILogger` correlation while the receive activity is active.

Hollywood must not copy these Phobos features:

- Akka.NET provider replacement;
- remote trace serialisation;
- cluster, reachability, or sharding metrics;
- sharding trace compression;
- actor paths or hierarchy dimensions;
- stash, persistence, scheduler, dead-letter, or EventStream hooks;
- message payloads or `message.ToString()` in telemetry;
- exporters or dashboards in the instrumentation package.

Those features have no matching Hollywood runtime concept. Adding them would expand the accepted local-runtime scope.

### Recommended package boundary

```text
Hollywood.Monitoring
├── references Hollywood
├── owns ActivitySource and Meter
├── owns OpenTelemetry builder extensions
├── owns filtering and bounded tags
└── attaches through one internal Hollywood instrumentation seam
```

Use actor type and message type as metric dimensions. Do not use actor name as a metric dimension. Actor names can have unbounded cardinality. Keep actor name on traces and logs only.

If zero core changes remain mandatory, do not create `Hollywood.Monitoring`. The current public interface cannot produce correct automatic actor observability.

## Unknowns

The following details remain unknown because the Phobos implementation is not public:

1. The exact proprietary actor-reference and `PhobosActorCell` class hierarchy.
2. The exact methods overridden for send, receive, lifecycle, stash, router, and remote paths.
3. The selection rule between `SpanEnvelope` and `UncompletedSpanEnvelope`.
4. The exact current `ActivityKind`, status mapping, and receive operation name. Historical receive spans use `Consumer`.
5. Whether the current implementation still backdates receive spans to UTC send-time ticks. The disclosed `2.3.1` implementation does.
6. The current baggage cleanup scope and the exact handling of sampling flags, suppressed contexts, and unsampled parents.
7. The exact fast path when no `ActivityListener` or meter listener exists.
8. The exact mailbox-depth read and observable-gauge callback.
9. The exact cluster-membership and sharding-state collection loops.
10. The exact serializer bindings, manifests, and rolling-upgrade guarantees.
11. The exact handling of context through stashing, routers, `PipeTo`, timers, and detached asynchronous work. Awaited `ReceiveAsync` work stays in the receive lifetime.
12. Whether any undisclosed IL or runtime hook exists. No public evidence indicates one.
13. The intended current documentation version. Public pages simultaneously describe `2.10.4`, `2.11.0`, and `2.12.0`.

## Documentation reviewed

The review followed the complete current article set rooted at the [Phobos documentation index](https://phobos.petabridge.com/articles/index.html). It also followed all reachable conceptual and legacy article links.

The principal pages were:

- [Visualize Your Akka.Streams Graphs with OpenTelemetry](https://petabridge.com/blog/akkadotnet-streams-opentelemetry-tracing/)
- [How We Made Phobos 2.4's OpenTelemetry Usage 62% Faster](https://petabridge.com/blog/phobos-2.4-opentelemetry-optimizations/)
- [installation](https://phobos.petabridge.com/articles/installation.html)
- [quick-start and ASP.NET Core](https://phobos.petabridge.com/articles/quickstart.html)
- [configuration and Akka.Hosting](https://phobos.petabridge.com/articles/configuration.html)
- [captured traces, metrics, and logs](https://phobos.petabridge.com/articles/captured-data.html)
- [trace and metric filtering](https://phobos.petabridge.com/articles/trace-filtering.html)
- [log correlation and migration](https://phobos.petabridge.com/articles/log-trace-correlation.html)
- [integrations](https://phobos.petabridge.com/articles/integrations.html)
- [performance](https://phobos.petabridge.com/articles/performance.html)
- [dashboards and metric inventory](https://phobos.petabridge.com/articles/dashboards.html)
- [release and migration history](https://phobos.petabridge.com/articles/releases/RELEASE_NOTES.html)
- [actor concepts](https://phobos.petabridge.com/articles/actor/index.html)
- [actor configuration](https://phobos.petabridge.com/articles/actor/configuration.html)
- [legacy actor data](https://phobos.petabridge.com/articles/actor/captured-data.html)
- [tracing concepts](https://phobos.petabridge.com/articles/tracing/index.html)
- [legacy tracing filters](https://phobos.petabridge.com/articles/tracing/filtering.html)
- [metrics concepts](https://phobos.petabridge.com/articles/monitoring/index.html)
- [custom metrics](https://phobos.petabridge.com/articles/monitoring/instrumentation.html)
- [setup index](https://phobos.petabridge.com/articles/setup/index.html)
- [deprecated 1.x migration page](https://phobos.petabridge.com/articles/setup/upgrading-phobos-1.0-to-2.0.html)

The review also read the linked official backend pages. Those pages describe exporters and older drivers. They do not expose additional actor instrumentation hooks.
