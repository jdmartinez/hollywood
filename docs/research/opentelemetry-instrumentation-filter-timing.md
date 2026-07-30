# OpenTelemetry instrumentation filter timing and propagation

## Scope

This report answers two Hollywood design questions.

1. A receive instrumentation filter should run when Hollywood starts message processing.
2. A rejected receive span should not stop trace-context propagation.

This report uses OpenTelemetry Specification commit [`9260a3a`](https://github.com/open-telemetry/opentelemetry-specification/tree/9260a3aee01c2b91f740be183f3766a1143cf4f5), Semantic Conventions commit [`96da7e1`](https://github.com/open-telemetry/semantic-conventions/tree/96da7e1fd4f4217583c81231e665d7ad9fe33476), OpenTelemetry .NET Contrib commit [`112ef1e`](https://github.com/open-telemetry/opentelemetry-dotnet-contrib/tree/112ef1e440063eac281c97c41041f92c4723a832), MassTransit commit [`62ab339`](https://github.com/MassTransit/MassTransit/tree/62ab339afa3bac2e9b3fe1769d0d35d7e44778e9), and Azure SDK for .NET commit [`f42a973`](https://github.com/Azure/azure-sdk-for-net/tree/f42a973eed8fd900ec675b8e1d5c931a71537cd6). The review date is 29 July 2026.

## Terms

| Mechanism | Decision | Correct time |
|---|---|---|
| Producer filter | Collect a `create` or `send` span. | When the producer creates or sends the message. OpenTelemetry defines these as producer operations. [Messaging operation types](https://github.com/open-telemetry/semantic-conventions/blob/96da7e1fd4f4217583c81231e665d7ad9fe33476/docs/messaging/messaging-spans.md#L231-L250) |
| Consumer filter | Collect a `receive` or `process` span. | When the library forwards the message to the caller or handler. [Consumer span timing](https://github.com/open-telemetry/semantic-conventions/blob/96da7e1fd4f4217583c81231e665d7ad9fe33476/docs/messaging/messaging-spans.md#L290-L307) |
| SDK sampling | Record or export a span after instrumentation requests span creation. | At span creation, after the SDK receives the parent, name, kind, initial attributes, and links. [SDK span creation](https://github.com/open-telemetry/opentelemetry-specification/blob/9260a3aee01c2b91f740be183f3766a1143cf4f5/specification/trace/sdk.md#L336-L350) |
| Context injection | Write trace context to an outgoing carrier. | Before the carrier crosses the deferred-work boundary. [Propagator operations](https://github.com/open-telemetry/opentelemetry-specification/blob/9260a3aee01c2b91f740be183f3766a1143cf4f5/specification/context/api-propagators.md#L81-L99) |
| Context extraction | Read trace context from an incoming carrier. | After the message is available and before consumer span creation. [Propagator operations](https://github.com/open-telemetry/opentelemetry-specification/blob/9260a3aee01c2b91f740be183f3766a1143cf4f5/specification/context/api-propagators.md#L81-L103) |

A producer filter and a consumer filter control different operations. SDK sampling is not an instrumentation filter. Context extraction is not a sampling decision. [Messaging operation types](https://github.com/open-telemetry/semantic-conventions/blob/96da7e1fd4f4217583c81231e665d7ad9fe33476/docs/messaging/messaging-spans.md#L231-L250) [SDK sampling](https://github.com/open-telemetry/opentelemetry-specification/blob/9260a3aee01c2b91f740be183f3766a1143cf4f5/specification/trace/sdk.md#L288-L319)

## Primary-source findings

### OpenTelemetry messaging conventions

A producer should attach a message creation context to each message. Every component must propagate that context to preserve producer-to-consumer correlation. [Context propagation](https://github.com/open-telemetry/semantic-conventions/blob/96da7e1fd4f4217583c81231e665d7ad9fe33476/docs/messaging/messaging-spans.md#L165-L188)

A push consumer span covers the callback or handler. A library must not create that span while the message is only prefetched or cached. [Consumer span timing](https://github.com/open-telemetry/semantic-conventions/blob/96da7e1fd4f4217583c81231e665d7ad9fe33476/docs/messaging/messaging-spans.md#L290-L307)

These rules place context capture at send time. They place the receive-span decision at processing time. [Producer spans](https://github.com/open-telemetry/semantic-conventions/blob/96da7e1fd4f4217583c81231e665d7ad9fe33476/docs/messaging/messaging-spans.md#L263-L288) [Consumer spans](https://github.com/open-telemetry/semantic-conventions/blob/96da7e1fd4f4217583c81231e665d7ad9fe33476/docs/messaging/messaging-spans.md#L290-L312)

OpenTelemetry sampling controls recording and export. A non-recording span still has a context, and the sampled flag propagates to child spans. [Sampling fields](https://github.com/open-telemetry/opentelemetry-specification/blob/9260a3aee01c2b91f740be183f3766a1143cf4f5/specification/trace/sdk.md#L298-L319) The no-SDK API also preserves an existing `SpanContext` through child operations and injection. [No-SDK propagation](https://github.com/open-telemetry/opentelemetry-specification/blob/9260a3aee01c2b91f740be183f3766a1143cf4f5/specification/trace/api.md#L858-L872)

### OpenTelemetry .NET HTTP instrumentation

The outgoing HTTP instrumentation injects context before it runs `FilterHttpRequestMessage`. Its source states that propagation occurs irrespective of sampling. [HTTP start path](https://github.com/open-telemetry/opentelemetry-dotnet-contrib/blob/112ef1e440063eac281c97c41041f92c4723a832/src/OpenTelemetry.Instrumentation.Http/Implementation/HttpHandlerDiagnosticListener.cs#L88-L109)

A rejected outgoing request clears recording flags. It does not remove the injected context. [HTTP filter rejection](https://github.com/open-telemetry/opentelemetry-dotnet-contrib/blob/112ef1e440063eac281c97c41041f92c4723a832/src/OpenTelemetry.Instrumentation.Http/Implementation/HttpHandlerDiagnosticListener.cs#L109-L127) The public option describes the filter as a telemetry collection filter. [HTTP filter contract](https://github.com/open-telemetry/opentelemetry-dotnet-contrib/blob/112ef1e440063eac281c97c41041f92c4723a832/src/OpenTelemetry.Instrumentation.Http/HttpClientTraceInstrumentationOptions.cs#L40-L60)

The ASP.NET Core instrumentation performs incoming extraction irrespective of sampling. It performs extraction before its `HttpContext` filter. [ASP.NET Core extraction](https://github.com/open-telemetry/opentelemetry-dotnet-contrib/blob/112ef1e440063eac281c97c41041f92c4723a832/src/OpenTelemetry.Instrumentation.AspNetCore/Implementation/HttpInListener.cs#L98-L150)

A rejected incoming request clears recording flags after extraction. The public option also describes only telemetry collection. [ASP.NET Core filter path](https://github.com/open-telemetry/opentelemetry-dotnet-contrib/blob/112ef1e440063eac281c97c41041f92c4723a832/src/OpenTelemetry.Instrumentation.AspNetCore/Implementation/HttpInListener.cs#L182-L208) [ASP.NET Core filter contract](https://github.com/open-telemetry/opentelemetry-dotnet-contrib/blob/112ef1e440063eac281c97c41041f92c4723a832/src/OpenTelemetry.Instrumentation.AspNetCore/AspNetCoreTraceInstrumentationOptions.cs#L43-L59)

These HTTP filters run after framework activity creation. They still evaluate the operation that each filter controls. [ASP.NET Core start-event order](https://github.com/open-telemetry/opentelemetry-dotnet-contrib/blob/112ef1e440063eac281c97c41041f92c4723a832/src/OpenTelemetry.Instrumentation.AspNetCore/Implementation/HttpInListener.cs#L98-L108) [HTTP client start path](https://github.com/open-telemetry/opentelemetry-dotnet-contrib/blob/112ef1e440063eac281c97c41041f92c4723a832/src/OpenTelemetry.Instrumentation.Http/Implementation/HttpHandlerDiagnosticListener.cs#L95-L109)

### Azure Service Bus

Azure Service Bus instruments each outgoing message in the send path. `InstrumentMessage` creates a producer scope and writes `traceparent` and `tracestate` into message properties. [Service Bus send path](https://github.com/Azure/azure-sdk-for-net/blob/f42a973eed8fd900ec675b8e1d5c931a71537cd6/sdk/servicebus/Azure.Messaging.ServiceBus/src/Sender/ServiceBusSender.cs#L251-L282) [Azure Core message instrumentation](https://github.com/Azure/azure-sdk-for-net/blob/f42a973eed8fd900ec675b8e1d5c931a71537cd6/sdk/core/Azure.Core/src/Shared/MessagingClientDiagnostics.cs#L152-L192)

The processor extracts the message context immediately before it starts the consumer scope. That scope then surrounds the awaited message handler. [Service Bus processor scope](https://github.com/Azure/azure-sdk-for-net/blob/f42a973eed8fd900ec675b8e1d5c931a71537cd6/sdk/servicebus/Azure.Messaging.ServiceBus/src/Processor/ReceiverManager.cs#L222-L240) [Service Bus extraction](https://github.com/Azure/azure-sdk-for-net/blob/f42a973eed8fd900ec675b8e1d5c931a71537cd6/sdk/servicebus/Azure.Messaging.ServiceBus/src/Diagnostics/DiagnosticExtensions.cs#L26-L37)

Azure supplies one deliberate exception. `IsDistributedTracingEnabled` disables activity creation for the client. [Azure diagnostics option](https://github.com/Azure/azure-sdk-for-net/blob/f42a973eed8fd900ec675b8e1d5c931a71537cd6/sdk/core/Azure.Core/src/DiagnosticsOptions.cs#L169-L172) In the message path, no new activity means no new trace property is written. Existing message trace properties remain unchanged. [Azure Core message instrumentation](https://github.com/Azure/azure-sdk-for-net/blob/f42a973eed8fd900ec675b8e1d5c931a71537cd6/sdk/core/Azure.Core/src/Shared/MessagingClientDiagnostics.cs#L165-L191)

This option is a global distributed-tracing switch. It is not a per-message consumer filter. [Azure diagnostics option](https://github.com/Azure/azure-sdk-for-net/blob/f42a973eed8fd900ec675b8e1d5c931a71537cd6/sdk/core/Azure.Core/src/DiagnosticsOptions.cs#L169-L172)

### MassTransit

MassTransit creates its receive activity when `ReceivePipeDispatcher` starts dispatch. The activity surrounds the receive pipeline and completion work. [Receive dispatch](https://github.com/MassTransit/MassTransit/blob/62ab339afa3bac2e9b3fe1769d0d35d7e44778e9/src/MassTransit/Transports/ReceivePipeDispatcher.cs#L47-L74)

MassTransit extracts the parent from transport headers inside `StartReceiveActivity`. It then creates and starts the consumer activity. [MassTransit receive activity](https://github.com/MassTransit/MassTransit/blob/62ab339afa3bac2e9b3fe1769d0d35d7e44778e9/src/MassTransit/Logging/Diagnostics/LogContextActivityExtensions.cs#L65-L100)

MassTransit couples producer propagation to producer activity creation. A null producer activity returns before `MT-Activity-Id` is written to message headers. [MassTransit producer activity](https://github.com/MassTransit/MassTransit/blob/62ab339afa3bac2e9b3fe1769d0d35d7e44778e9/src/MassTransit/Logging/Diagnostics/LogContextActivityExtensions.cs#L17-L34) [MassTransit header write](https://github.com/MassTransit/MassTransit/blob/62ab339afa3bac2e9b3fe1769d0d35d7e44778e9/src/MassTransit/Logging/Diagnostics/LogContextActivityExtensions.cs#L218-L239)

This coupling is an exception to the OpenTelemetry .NET HTTP pattern. It means source disablement can suppress both MassTransit spans and MassTransit propagation. [MassTransit producer activity](https://github.com/MassTransit/MassTransit/blob/62ab339afa3bac2e9b3fe1769d0d35d7e44778e9/src/MassTransit/Logging/Diagnostics/LogContextActivityExtensions.cs#L17-L34) [HTTP propagation order](https://github.com/open-telemetry/opentelemetry-dotnet-contrib/blob/112ef1e440063eac281c97c41041f92c4723a832/src/OpenTelemetry.Instrumentation.Http/Implementation/HttpHandlerDiagnosticListener.cs#L88-L127)

## Common pattern and exceptions

The common operation timing is consistent.

1. The producer captures or creates context when it sends the message. [Messaging context propagation](https://github.com/open-telemetry/semantic-conventions/blob/96da7e1fd4f4217583c81231e665d7ad9fe33476/docs/messaging/messaging-spans.md#L165-L188)
2. The carrier retains that context during queued or deferred work. [Messaging context propagation](https://github.com/open-telemetry/semantic-conventions/blob/96da7e1fd4f4217583c81231e665d7ad9fe33476/docs/messaging/messaging-spans.md#L178-L188)
3. The consumer extracts context when processing starts. Azure Service Bus and MassTransit both use this order. [Azure consumer path](https://github.com/Azure/azure-sdk-for-net/blob/f42a973eed8fd900ec675b8e1d5c931a71537cd6/sdk/servicebus/Azure.Messaging.ServiceBus/src/Processor/ReceiverManager.cs#L222-L240) [MassTransit consumer path](https://github.com/MassTransit/MassTransit/blob/62ab339afa3bac2e9b3fe1769d0d35d7e44778e9/src/MassTransit/Logging/Diagnostics/LogContextActivityExtensions.cs#L65-L100)
4. The consumer span covers actual caller or handler work. It does not cover idle queue time or prefetch time. [Consumer span timing](https://github.com/open-telemetry/semantic-conventions/blob/96da7e1fd4f4217583c81231e665d7ad9fe33476/docs/messaging/messaging-spans.md#L290-L307)

The common filter effect is also consistent in the explicit OpenTelemetry .NET filters. Filtering disables span collection but preserves extraction or injection. [HTTP client](https://github.com/open-telemetry/opentelemetry-dotnet-contrib/blob/112ef1e440063eac281c97c41041f92c4723a832/src/OpenTelemetry.Instrumentation.Http/Implementation/HttpHandlerDiagnosticListener.cs#L88-L127) [ASP.NET Core extraction](https://github.com/open-telemetry/opentelemetry-dotnet-contrib/blob/112ef1e440063eac281c97c41041f92c4723a832/src/OpenTelemetry.Instrumentation.AspNetCore/Implementation/HttpInListener.cs#L124-L150) [ASP.NET Core filter](https://github.com/open-telemetry/opentelemetry-dotnet-contrib/blob/112ef1e440063eac281c97c41041f92c4723a832/src/OpenTelemetry.Instrumentation.AspNetCore/Implementation/HttpInListener.cs#L182-L208)

Two exceptions suppress both concerns. Azure can disable distributed tracing globally. MassTransit can omit propagation when no producer activity exists. Neither exception is a per-message receive-filter design. [Azure Core](https://github.com/Azure/azure-sdk-for-net/blob/f42a973eed8fd900ec675b8e1d5c931a71537cd6/sdk/core/Azure.Core/src/Shared/MessagingClientDiagnostics.cs#L165-L191) [MassTransit](https://github.com/MassTransit/MassTransit/blob/62ab339afa3bac2e9b3fe1769d0d35d7e44778e9/src/MassTransit/Logging/Diagnostics/LogContextActivityExtensions.cs#L17-L34)

## Recommendation for Hollywood

Hollywood should use these rules.

1. Capture the current trace context into the envelope at send time. Do this independently of the receive filter. OpenTelemetry requires the message creation context to cross the deferred boundary. [Messaging context propagation](https://github.com/open-telemetry/semantic-conventions/blob/96da7e1fd4f4217583c81231e665d7ad9fe33476/docs/messaging/messaging-spans.md#L165-L188)
2. Run the receive instrumentation filter in `ActorCell` when processing starts. Run it before receive activity creation. The filter then controls the operation that it describes. [Consumer span timing](https://github.com/open-telemetry/semantic-conventions/blob/96da7e1fd4f4217583c81231e665d7ad9fe33476/docs/messaging/messaging-spans.md#L290-L307)
3. Let a rejected filter suppress only the receive activity. Keep the envelope context active during actor behaviour and nested sends. OpenTelemetry separates non-recording state from propagated `SpanContext`. [SDK sampling](https://github.com/open-telemetry/opentelemetry-specification/blob/9260a3aee01c2b91f740be183f3766a1143cf4f5/specification/trace/sdk.md#L298-L319) [No-SDK propagation](https://github.com/open-telemetry/opentelemetry-specification/blob/9260a3aee01c2b91f740be183f3766a1143cf4f5/specification/trace/api.md#L858-L872)
4. Keep producer filtering separate. A producer filter can control a send activity at `Tell`, but it must not decide whether a future receive activity exists. [Producer and consumer operations](https://github.com/open-telemetry/semantic-conventions/blob/96da7e1fd4f4217583c81231e665d7ad9fe33476/docs/messaging/messaging-spans.md#L231-L250)
5. Add a separate propagation switch only for an explicit global disablement or trust-boundary policy. Do not give that meaning to a receive-span filter. The reviewed Azure global switch demonstrates the separate control. [Azure diagnostics option](https://github.com/Azure/azure-sdk-for-net/blob/f42a973eed8fd900ec675b8e1d5c931a71537cd6/sdk/core/Azure.Core/src/DiagnosticsOptions.cs#L169-L172)

This design prevents a filtered actor from breaking trace continuity for later actor messages. It also keeps the filter decision close to the actor and message that it evaluates. [Consumer timing](https://github.com/open-telemetry/semantic-conventions/blob/96da7e1fd4f4217583c81231e665d7ad9fe33476/docs/messaging/messaging-spans.md#L290-L312) [Context continuity](https://github.com/open-telemetry/semantic-conventions/blob/96da7e1fd4f4217583c81231e665d7ad9fe33476/docs/messaging/messaging-spans.md#L165-L188)
