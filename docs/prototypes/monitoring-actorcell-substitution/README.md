# MonitoringActorCell substitution prototype

> **PROTOTYPE — disposable code**
>
> This prototype validates an internal substitution seam. It is not production code. It uses an in-memory queue and deterministic scheduling.

## Question

Can `Hollywood.Monitoring` replace the normal `ActorCell` and observe send, receive, ask, lifecycle, failure, unhandled-message, and mailbox boundaries? The normal `ActorCell` must contain no monitoring branch or monitoring allocation.

## Verdict

Yes, with these internal seams:

1. `ActorSystem` selects `ActorCell` or `MonitoringActorCell` before the first spawn.
2. The actor reference delegates envelope creation, enqueue, and `Ask<T>` reply-reference creation to the selected cell.
3. `MonitoringActorCell` uses a monitoring envelope only when context propagation is active.
4. The cell keeps one invalidatable invocation across awaited actor work.
5. A filtered receive keeps the incoming carrier without creating an activity.
6. An invalid detached invocation suppresses stale `Activity.Current` context and the implicit sender.
7. The normal cell owns receive, restart, and stop ordering. The monitoring cell wraps the internal boundaries.

The current architecture sends directly from the actor reference to the mailbox. That path cannot support send context or monitored ask creation. The final design must move those two operations behind the selected cell.

The user accepted this substitution model during the prototype review.

The allocation check compares 10,000 warmed `Tell` calls. On the local run, both paths allocated `56.59` bytes per call. The disabled monitoring path created no carrier and no monitoring record. This result proves path parity in the prototype. It does not define a production benchmark threshold.

## Scenarios

1. Cell substitution and activation.
2. Awaited send and receive context.
3. Filtered continuity and detached invalidation.
4. Ask terminal events and FIFO order.
5. Failure, unhandled message, and restart.
6. Stop and mailbox ordering.
7. Fully disabled allocation path.

## Run

Interactive validation:

```sh
dotnet run --project docs/prototypes/monitoring-actorcell-substitution
```

Run all deterministic checks:

```sh
dotnet run --project docs/prototypes/monitoring-actorcell-substitution -- --all
```

The prototype uses only .NET APIs. It does not reference the OpenTelemetry SDK.
