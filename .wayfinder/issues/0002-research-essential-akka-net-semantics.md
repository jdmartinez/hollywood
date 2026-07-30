---
id: WF-0002
title: Research the essential Akka.NET semantics
status: closed
labels:
  - wayfinder:research
assignee: jdmartinez
parent: "[Specify a minimum local actor runtime](0001-specify-minimum-local-actor-runtime.md)"
blocked_by: []
---

## Question

What observable semantics and internal flow does Akka.NET use for `ActorCell`, mailboxes, dispatch, `Tell`, senders, restart, `Become`, and `Ask`? What process does Akka.Hosting use? Identify the properties that the small runtime must keep. Use official documentation and source code. Also use the video and example that the user supplied. Link a Markdown research summary as an asset.

## Resolution comments

Research asset: [Essential Akka.NET semantics for a local runtime](../../docs/research/akka-net-essential-semantics.md).

Keep a stable reference and cell, an unbounded FIFO mailbox, sender envelopes, and serial message processing. `Tell` only queues an envelope. Preserve order for each sender and receiver pair, but do not promise a total order across concurrent senders.

A restart discards the failed message and replaces only the actor instance. The mailbox, cell, and reference remain. `Become` replaces the active behaviour. A restart restores the initial behaviour.

`Ask<T>` uses a private reply sink. The first correctly typed response completes it. Timeout or cancellation ends only the wait. It does not remove queued work. Hosting registers singleton runtime and registry services, starts configured actors in order, propagates start failures, and stops actors with the host. Each actor creates and disposes its own DI scopes.

The small runtime does not need a dispatcher abstraction, message batches, temporary actors, actor paths, dead letters, or a supervision tree. An actor creates and disposes its own DI scopes, as Akka.DependencyInjection recommends. Existing tickets cover the remaining public API, Ask, Hosting, shutdown, and restart decisions.
