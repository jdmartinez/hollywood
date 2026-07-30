---
id: WF-0005
title: Define Ask and streaming interoperability
status: closed
labels:
  - wayfinder:grilling
assignee: jdmartinez
parent: "[Specify a minimum local actor runtime](0001-specify-minimum-local-actor-runtime.md)"
blocked_by:
  - "[Define the public runtime contract](0003-define-public-runtime-contract.md)"
---

## Question

What is the exact contract of `Ask<T>` for one response? Define cancellation, token-based timeouts, an incorrect response type, a stopped actor, and multiple responses. Define the lifecycle of an `IAsyncEnumerable<T>` or `ChannelReader<T>` response that an SSE endpoint consumes.

## Resolution comments

Add this method to `IActorRef`:

```csharp
Task<T> Ask<T>(
    object message,
    CancellationToken cancellationToken);
```

Each ask creates one private reply reference and queues the request with that reference as `Sender`. The request has the same mailbox priority as `Tell`. A null request is invalid.

The first response settles the task. A response assignable to `T` completes it. Any other response faults it with `InvalidCastException`. The reply reference discards all later responses. The runtime has no special failure response type. An actor can use an application result type for an expected failure.

An already-cancelled token returns a cancelled task and prevents queuing. Later cancellation stops only the wait. It does not remove queued work or cancel actor work. The first terminal event wins when cancellation and a response race. The reply reference discards a response after cancellation.

The cancellation token is mandatory and has no default. The API has no timeout parameter or default timeout. A caller can use `CancellationTokenSource.CancelAfter`. This produces normal task cancellation, not `TimeoutException`.

A stopping or stopped reference discards the request. `ActorRefs.Nobody` does the same. The ask then waits for cancellation, or waits without a limit when its token cannot cancel. The runtime has no dead-letter queue. An actor failure and restart do not complete the ask.

`IAsyncEnumerable<TItem>` and `ChannelReader<TItem>` are ordinary response types. The ask completes when it receives the response object. The runtime does not enumerate, buffer, cancel, complete, or dispose it. SSE and stream lifecycle management belong to the caller and the application stream implementation.
