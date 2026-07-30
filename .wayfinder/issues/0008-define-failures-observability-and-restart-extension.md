---
id: WF-0008
title: Define failures, observability, and restart extension
status: closed
labels:
  - wayfinder:grilling
assignee: jdmartinez
parent: "[Specify a minimum local actor runtime](0001-specify-minimum-local-actor-runtime.md)"
blocked_by:
  - "[Validate the ActorCell state machine](0004-validate-actorcell-state-machine.md)"
  - "[Define explicit snapshot persistence](0006-define-explicit-snapshot-persistence.md)"
  - "[Define Hosting, DI, and ActorRegistry](0007-define-hosting-di-and-actorregistry.md)"
---

## Question

What data must the `ActorSystem` failure event contain? Define which exceptions cause a restart. Define the result of repeated failures and failures during actor creation or recovery. Define one small extension point for future restart policies. Do not add configurable supervision now.

## Research asset

[Akka.NET OpenTelemetry-compatible observability](../../docs/research/akka-net-opentelemetry-observability.md)

## Resolution comments

Use this public failure report and constructor:

```csharp
public sealed record ActorFailure(
    string ActorName,
    Type ActorType,
    Type? MessageType,
    Exception Exception);

public sealed class ActorSystem : IAsyncDisposable
{
    public ActorSystem(
        IActorStateStore? stateStore = null,
        Action<ActorFailure>? onFailure = null);
}
```

The optional parameters replace the separate parameterless and state-store constructors. A null state store means that snapshot actors cannot spawn. Their existing `InvalidOperationException` rule remains.

`ActorName` uses the exact spelling from the actor reference. `ActorType` is the current actor instance type. A replacement-construction failure uses the last instance type because no replacement exists. `MessageType` is the current message type for a behaviour or snapshot-save failure. It is null for construction, `PreStartAsync`, recovery, `PostStopAsync`, and unexpected runtime failures. `Exception` is the original exception. A null factory result and retained-instance reuse produce `InvalidOperationException`.

An initial construction, `PreStartAsync`, or recovery failure does not call `onFailure`. `SpawnAsync` returns that original exception. `PostStopAsync` still runs when an instance exists. A secondary `PostStopAsync` failure during failed-spawn cleanup calls `onFailure` once because `SpawnAsync` must preserve the original startup exception.

When `onFailure` is null, `ActorSystem` writes one `Trace.TraceError` entry. A supplied callback replaces this default log. The callback runs synchronously. Its exception does not change actor processing, restart, stop, spawn, or shutdown. The runtime ignores that callback exception.

Every exception from an active behaviour, including `OperationCanceledException`, fails the current message. The runtime discards that message and reports one `ActorFailure`. If the cell still accepts messages, it calls `PostStopAsync` and creates a replacement. If stop already won the lifecycle gate, the runtime reports the failure but continues the stop without replacement.

A failed or cancelled snapshot save keeps the existing restart rule. The first failed save takes precedence if the behaviour later throws. The runtime reports one failed-message `ActorFailure`; it does not create `AggregateException` or report the later behaviour exception. A separate `PostStopAsync` failure still produces its own report.

A successful replacement resets the actor to normal processing. The runtime has no restart count, time window, limit, delay, or backoff. Each later failed message can cause another restart.

A replacement-construction failure stops the actor identity without another retry. A replacement `PreStartAsync` or recovery failure first calls `PostStopAsync` on the replacement instance. Each failure is reported once. The cell then permanently stops, discards pending messages, releases the exact name, and leaves the old reference stopped. A later `SpawnAsync` with the released name creates a new identity and can try again.

A `PostStopAsync` failure always produces an `ActorFailure`. Cleanup continues. Replacement continues after failed-instance cleanup unless stop won the gate. Final stop and failed-startup cleanup also continue. `PostStopAsync` has no token or timeout. It must complete and must not wait for actors.

An outer `ActorCell` loop guard contains every unexpected runtime exception. After readiness, it reports the exception once. Before readiness, `SpawnAsync` returns it without a duplicate report. The cell then permanently stops, discards pending messages, and releases the name. It does not restart the loop.

Keep the future restart-policy seam as one private decision function:

```csharp
private static bool ShouldRestart(ActorFailure failure)
```

The first version returns true for every failed message while the cell still accepts messages. Do not add a public policy, strategy interface, failure counter, exception mapping, or configurable supervision.

`Unhandled` writes one `Trace.TraceWarning` entry with the actor name, actor type, and message type. It does not include the message payload or sender. It discards the message and does not restart the actor or call `onFailure`.

Do not add `ActivitySource`, `Meter`, trace-context propagation, or an OpenTelemetry dependency in the first version. Hosting can supply an `onFailure` callback that writes through `ILogger`. The package decision will place that adapter and its dependency.
