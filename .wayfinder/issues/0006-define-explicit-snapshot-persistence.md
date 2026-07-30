---
id: WF-0006
title: Define explicit snapshot persistence
status: closed
labels:
  - wayfinder:grilling
assignee: jdmartinez
parent: "[Specify a minimum local actor runtime](0001-specify-minimum-local-actor-runtime.md)"
blocked_by:
  - "[Define the public runtime contract](0003-define-public-runtime-contract.md)"
  - "[Validate the ActorCell state machine](0004-validate-actorcell-state-machine.md)"
---

## Question

What minimum contract lets an actor use explicit snapshots? Define how the actor declares, saves, and restores its state. Define serialisation, the binary `IActorStateStore` contract, cancellation, failed writes, and incompatible snapshots. Define how restored state changes the initial behaviour. Use the exact case-sensitive actor name as the storage key. Do not include storage-specific information.

## Resolution comments

Use this public snapshot API:

```csharp
public abstract class SnapshotActor : Actor
{
    protected ValueTask SaveAsync(
        object snapshot,
        CancellationToken cancellationToken = default);

    protected abstract ValueTask RestoreAsync(
        object snapshot,
        CancellationToken cancellationToken);
}

public abstract record SnapshotResult
{
    private SnapshotResult() { }

    public sealed record Found : SnapshotResult
    {
        public Found(object snapshot) =>
            Snapshot = snapshot
                ?? throw new ArgumentNullException(nameof(snapshot));

        public object Snapshot { get; }
    }

    public sealed record NotFound : SnapshotResult;
}

public interface IActorStateStore
{
    ValueTask<SnapshotResult> LoadAsync(
        string key,
        CancellationToken cancellationToken = default);

    ValueTask SaveAsync(
        string key,
        object snapshot,
        CancellationToken cancellationToken = default);
}
```

An actor declares snapshot persistence when it derives from `SnapshotActor`. `SaveAsync` and `RestoreAsync` use `object` to follow the minimum Akka.Persistence snapshot shape. They do not use a generic state type. Null snapshots and null load results are invalid. `SnapshotResult.NotFound` is the only absent value.

The snapshot object must be immutable. The actor decides its shape and when to save it. The application adapter controls serialisation and maps the object to its existing data model. The runtime has no serializer and no binary snapshot format.

One `IActorStateStore` belongs to an `ActorSystem`. The final constructor accepts an optional `IActorStateStore` and optional failure callback, as defined in [Define failures, observability, and restart extension](0008-define-failures-observability-and-restart-extension.md). Hosting obtains the optional store from DI. Spawning a `SnapshotActor` without a configured store causes `InvalidOperationException`. The failed spawn discards queued messages and releases its name.

The store must support concurrent operations for different keys. Actor code must await each `SaveAsync` call before it starts another save. The runtime does not correct simultaneous saves from one actor.

The runtime creates the actor instance and calls `PreStartAsync` before recovery. It does this on initial spawn and after each restart. It then loads a snapshot before message processing. `SnapshotResult.NotFound` keeps the state and behaviour selected during construction or `PreStartAsync`. `SnapshotResult.Found` calls `RestoreAsync` before message processing continues. `RestoreAsync` updates actor state and can call `Become`.

`SaveAsync` is valid only during message handling. A call during construction, `PreStartAsync`, restore, or `PostStopAsync` throws `InvalidOperationException`. A detached call also throws `InvalidOperationException`. `Become` remains valid during construction, `PreStartAsync`, restore, and message handling. It has no effect during `PostStopAsync`.

A save replaces the snapshot for its key atomically. Successful completion means a later load can obtain the new snapshot. A failed save leaves the last confirmed snapshot unchanged. The store can accept cancellation before commit. It must report success after commit, even if the token is then cancelled.

Any failed or cancelled save fails the current message and causes a restart from the last confirmed snapshot. This rule still applies if actor code catches the operation exception. A successful save remains valid if later work in the same message fails. A stop does not cancel an active save. It waits for the message. A save failure during stop is reported, but the runtime does not create a replacement.

The cell cancels active `LoadAsync` and `RestoreAsync` calls when the actor stops. Stop waits for those calls to return. This cancellation is a normal stop and does not cause a restart.

The actor validates the object in `RestoreAsync`. It throws `InvalidDataException` for an incompatible type or value. Load, deserialisation, and restore exceptions are recovery failures. The runtime keeps the incompatible snapshot and does not process messages. [Define failures, observability, and restart extension](0008-define-failures-observability-and-restart-extension.md) will define whether a recovery failure retries or stops.

The runtime passes the exact actor name to the store. Name and key comparison use `StringComparer.Ordinal` and are case-sensitive. `IActorRef.Name` and the snapshot key preserve the supplied spelling. The application adapter can add a namespace.

The contract has one current snapshot for each key. It has no metadata, selection criteria, history, delete operation, event journal, or in-memory outage fallback.
