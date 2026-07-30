# ActorCell state-machine prototype

> **PROTOTYPE — disposable code**
>
> This prototype validates only the three-state gate and race ordering. It keeps the earlier case-insensitive name check and stops a reserved spawn before startup completes. These two checks are not final runtime requirements. The final acceptance suite requires case-sensitive names and lets a reserved spawn become ready before shutdown stops it. The prototype also does not validate `PreStartAsync`, `PostStopAsync` before restart, actor-owned DI scopes, or the outer loop guard.

## Question

Can one mailbox loop and three shared lifecycle states prevent races during actor start, recovery, processing, restart, stop, name reuse, and shutdown?

The shared states are `Accepting`, `Stopping`, and `Stopped`. Start, recovery, wait, processing, restart, and cleanup are phases owned by one loop. A small gate decides whether stop or the next message starts first.

## Run

Interactive validation:

```sh
dotnet run --project docs/prototypes/actorcell-state-machine
```

Run all deterministic race checks:

```sh
dotnet run --project docs/prototypes/actorcell-state-machine -- --all
```

The prototype keeps all state in memory. It uses only .NET APIs.
