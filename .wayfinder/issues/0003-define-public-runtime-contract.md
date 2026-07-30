---
id: WF-0003
title: Define the public runtime contract
status: closed
labels:
  - wayfinder:grilling
assignee: jdmartinez
parent: "[Specify a minimum local actor runtime](0001-specify-minimum-local-actor-runtime.md)"
blocked_by: []
---

## Question

What is the minimum complete public API for `Actor`, `IActorRef`, `ActorRefs.Nobody`, `ActorSystem`, and `ActorRegistry`? Define typed receive registration, `Tell`, `Self`, `Sender`, and `Become`. Define visibility, identity, null handling, actor factories, unhandled messages, spawning by name, factory conflicts, explicit asynchronous stop, `PostStop`, name reuse, and stale references. Keep `ActorRegistry` limited to selected references. Include only the agreed simplified part of the Akka.NET receive API.

## Resolution comments

Use this public core API. The following block shows signatures only. Concrete class members require bodies.

```csharp
public abstract class Actor
{
    protected Actor();

    protected IActorRef Self { get; }
    protected IActorRef Sender { get; }

    protected virtual ValueTask PreStartAsync(
        CancellationToken cancellationToken)
        => ValueTask.CompletedTask;

    protected void Receive<T>(Action<T> handler);
    protected void ReceiveAsync<T>(Func<T, ValueTask> handler);

    protected void Become(Action configure);
    protected void Stop();
    protected void Unhandled(object message);

    protected virtual ValueTask PostStopAsync()
        => ValueTask.CompletedTask;
}

public interface IActorRef
{
    string Name { get; }

    void Tell(object message);
    void Tell(object message, IActorRef sender);
}

public static class ActorRefs
{
    public static IActorRef Nobody { get; }
}

public sealed class ActorSystem : IAsyncDisposable
{
    public ActorSystem();

    public Task<IActorRef> SpawnAsync(
        string name,
        Func<Actor> factory,
        CancellationToken cancellationToken = default);

    public Task StopAsync(
        IActorRef actor,
        CancellationToken cancellationToken = default);

    public ValueTask DisposeAsync();
}

public sealed class ActorRegistry
{
    public ActorRegistry();

    public void Register<TKey>(IActorRef actor);
    public IActorRef Get<TKey>();
    public bool TryGet<TKey>(out IActorRef actor);
}
```

`Receive<T>` registers one synchronous typed handler. `ReceiveAsync<T>` registers one asynchronous typed handler. The cell awaits an asynchronous handler before it processes the next message.

Direct `Receive<T>` and `ReceiveAsync<T>` calls are valid only during actor construction. The same methods are valid inside the configuration action supplied to `Become`. Other calls throw `InvalidOperationException`.

A handler matches when its registered type is assignable from the message runtime type. The runtime checks handlers in registration order. The first compatible handler handles the message. The runtime does not prefer the most specific type. It automatically calls `Unhandled` when no handler matches.

One behaviour cannot register the same type twice. An unconditional `Receive<object>` or `ReceiveAsync<object>` registration must be last. A duplicate type or later registration throws `InvalidOperationException`. A null handler throws `ArgumentNullException`.

`Become(Action)` builds and replaces the complete handler set for later messages. It is valid during construction, `PreStartAsync`, snapshot restore, and message handling. It has no effect during `PostStopAsync`. A detached call throws `InvalidOperationException`. A null configuration action is invalid.

The first version has no separate `ReceiveActor` class. It has no receive predicates, `ReceiveAny`, runtime `Type` receive overloads, boolean-returning handlers, behaviour stacks, or `Unbecome`.

`Actor` has protected `Self`, `Sender`, `Receive`, `ReceiveAsync`, `Become`, and `Stop`. Only `SnapshotActor` has protected `SaveAsync`. There is no public `ActorContext`.

One internal, invalidatable `AsyncLocal<ActorInvocation>` carries the active invocation. `Self` is valid during construction and remains the reference for that spawn. `Sender` is the envelope sender during message handling. It is `ActorRefs.Nobody` at all other times. One-argument `Tell` uses the invocation's `Self` during awaited runtime work. Invalidation makes it use `Nobody` outside runtime work and in detached work that outlives that work. Detached `Become`, `Stop`, and `SaveAsync` calls throw `InvalidOperationException`. Explicit sender values cannot be null. `Tell` only queues an envelope.

`ActorRefs.Nobody` is one non-null singleton named `$nobody`. It discards valid messages. It replaces Akka.NET's separate `Nobody` and null `NoSender` values.

`SpawnAsync` retains `Func<Actor>` for restarts. Each invocation must return a fresh actor. During restart, `ReferenceEquals` rejects immediate reuse of the failed instance with `InvalidOperationException`. A null factory result also causes `InvalidOperationException`.

`SpawnAsync` completes only after construction, `PreStartAsync`, and initial recovery succeed. `PreStartAsync(CancellationToken)` runs after construction and before snapshot loading on initial spawn and restart. An initial `PreStartAsync` failure follows the construction-failure path. It runs `PostStopAsync`, propagates the original exception without a wrapper, does not call the failure callback for that original exception, discards queued messages, and releases the name. A secondary `PostStopAsync` failure is reported once. A restart `PreStartAsync` failure is reported and permanently stops the actor.

Names cannot be null, empty, whitespace-only, padded with whitespace, or `$nobody`. All other text is valid. Name uniqueness uses `StringComparer.Ordinal` and is case-sensitive. `IActorRef.Name` and the snapshot key use the exact supplied name. A duplicate spawn fails with `InvalidOperationException`, whether or not its factory matches. The system does not provide lookup by name.

Reference equality identifies one spawn. A completed stop releases the name. A later spawn with that name returns a new reference. The old reference keeps its name, stays stopped, discards messages, and never redirects.

Protected `Actor.Stop()` is non-blocking and is valid only during message handling. It lets the current message complete and prevents selection of another message. A detached call or a call during construction, `PreStartAsync`, or restore throws `InvalidOperationException`. A call during `PostStopAsync` has no effect.

`StopAsync` is idempotent. The current message finishes. The cell then calls `PostStopAsync`, discards pending and later messages, releases resources, and releases the name. Calling `ActorSystem.StopAsync(Self)` from active actor work throws `InvalidOperationException`. Cancellation stops only the wait. `Nobody` and a stopped local reference complete immediately. A foreign reference causes `ArgumentException`. A null reference causes `ArgumentNullException`.

`PostStopAsync` has no cancellation token or timeout. It must complete. Actor implementations must not wait for actors from this hook. A hook failure is reported, but cleanup continues.

`DisposeAsync` rejects new spawns and stops all actors. A spawn that reserved its name before shutdown completes construction, `PreStartAsync`, and recovery, returns its reference, and is then stopped by shutdown. `ActorSystem` operations are thread-safe. A spawn after shutdown begins causes `ObjectDisposedException`. Repeated disposal is idempotent.

`Unhandled` reports and discards an unsupported message. It does not throw or restart the actor. [Define failures, observability, and restart extension](0008-define-failures-observability-and-restart-extension.md) will define the report.

`ActorRegistry` is an independent, write-once typed map with a public constructor. It contains only selected references. An unconstrained key type identifies an application role. A duplicate key causes `InvalidOperationException`. Missing `Get<TKey>` causes `KeyNotFoundException`. Missing `TryGet<TKey>` returns `false` and outputs `ActorRefs.Nobody`. Registration rejects null and `Nobody`. The registry has no wait, discovery, removal, or replacement operation.

Only `Actor`, `IActorRef`, `ActorRefs`, `ActorSystem`, and `ActorRegistry` are public core types in this contract. Cells, envelopes, mailboxes, `ActorInvocation`, any actor context, and concrete reference types remain internal. The API uses standard .NET exceptions only.
