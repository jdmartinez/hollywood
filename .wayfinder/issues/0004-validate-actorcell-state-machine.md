---
id: WF-0004
title: Validate the ActorCell state machine
status: closed
labels:
  - wayfinder:prototype
assignee: jdmartinez
parent: "[Specify a minimum local actor runtime](0001-specify-minimum-local-actor-runtime.md)"
blocked_by:
  - "[Research the essential Akka.NET semantics](0002-research-essential-akka-net-semantics.md)"
  - "[Define the public runtime contract](0003-define-public-runtime-contract.md)"
---

## Question

What minimum `ActorCell` state machine prevents race conditions during start, wait, message processing, restart, snapshot recovery, explicit stop, name release and reuse, and host shutdown? Other threads can call `Tell`, spawn the same name, or request stop during these operations. Include `PostStop` failure and stale-reference behaviour. Build a disposable prototype that checks each transition. Link the prototype as an asset and validate it with the user.

## Prototype asset

[ActorCell state-machine prototype](../../docs/prototypes/actorcell-state-machine/README.md)

Run all checks:

```sh
dotnet run --project docs/prototypes/actorcell-state-machine -- --all
```

All seven deterministic scenarios pass locally. The user ran the checks and confirmed the three-state gate model. The disposable prototype retains the earlier case-insensitive name check and stops a reserved spawn before startup completes. These checks are not final requirements. Later decisions also add `PreStartAsync`, restart cleanup, actor-owned DI scopes, and the outer loop guard. The prototype does not validate those rules.

## Resolution comments

Use only three shared lifecycle states: `Accepting`, `Stopping`, and `Stopped`. One asynchronous mailbox loop owns `PreStartAsync`, recovery, wait, message processing, restart, and final cleanup. A small cell gate decides whether stop or the next mailbox read starts first.

`ActorCell` owns one internal `Mailbox`. `Mailbox` owns the `Channel<Envelope>` and does not expose its reader or writer. It provides only enqueue, wait, take, complete, and discard operations. `ActorCell` keeps lifecycle and stop coordination. Do not add public mailbox APIs or an Akka.NET-style mailbox hierarchy.

`Tell` queues while the cell is `Accepting`, including construction through `Self`, `PreStartAsync`, recovery, wait, processing, and restart. Stop changes the cell to `Stopping` and closes the channel writer. A message selected before this change finishes. The loop selects no next message and discards all other messages. Cancellation stops only a `StopAsync` wait.

Protected `Actor.Stop()` is non-blocking and valid only during message handling. A detached call or a call during construction, `PreStartAsync`, or restore throws `InvalidOperationException`. A call during `PostStopAsync` has no effect. Calling `ActorSystem.StopAsync(Self)` from active actor work also throws `InvalidOperationException`.

A failed message starts restart. Restart calls `PostStopAsync` on the failed instance before it creates the replacement. It then runs `PreStartAsync` before snapshot loading. A hook failure is reported, but replacement can continue. A stop during failed-instance cleanup prevents replacement creation. A stop during replacement `PreStartAsync`, load, or restore cancels the active operation and waits for it to return before final cleanup. A replacement construction, `PreStartAsync`, or recovery failure is reported and permanently stops the actor.

Final cleanup calls `PostStopAsync` on the current live instance. The hook has no token or timeout. It must complete and must not wait for actors. A hook failure is reported, but cleanup continues. The loop then discards pending messages, changes the cell to `Stopped`, and releases the name. Stop completion follows name release.

The actor system reserves names with `StringComparer.Ordinal` before factory work. It removes a name only when the stored cell is the cell that completed. Name reuse creates a new cell and reference. An old reference remains stopped and cannot affect the replacement.

System shutdown rejects new spawns. A spawn that reserved its name earlier completes construction, `PreStartAsync`, and recovery and returns its reference. Shutdown then stops it. Disposal completes after all cells stop and release their names.

An outer `ActorCell` loop guard catches an unexpected runtime exception. It reports the exception, permanently stops the actor, discards pending messages, and releases the name.

The prototype checks construction, recovery, mailbox wait, processing, restart, stop during restart, restart recovery, `PostStopAsync` failure, name reuse, stale references, and shutdown races. The final acceptance suite adds checks for `PreStartAsync`, protected stop, case-sensitive names, the revised shutdown race, and the outer loop guard.
