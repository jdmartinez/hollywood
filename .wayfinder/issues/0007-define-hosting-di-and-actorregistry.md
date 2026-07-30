---
id: WF-0007
title: Define Hosting, DI, and ActorRegistry
status: closed
labels:
  - wayfinder:grilling
assignee: jdmartinez
parent: "[Specify a minimum local actor runtime](0001-specify-minimum-local-actor-runtime.md)"
blocked_by:
  - "[Research the essential Akka.NET semantics](0002-research-essential-akka-net-semantics.md)"
  - "[Define the public runtime contract](0003-define-public-runtime-contract.md)"
---

## Question

What minimum integration with `Microsoft.Extensions.Hosting` and DI copies the essential Akka.Hosting process? Define registration, configured actor spawning during host start, dynamic actor spawning, dependency scopes, restart, explicit-stop disposal, typed `ActorRegistry` keys, Minimal API resolution, and host shutdown. Also define the result of a spawn or recovery failure during host start or dynamic spawning.

## Resolution comments

Use this fluent Hosting API:

```csharp
public static IServiceCollection AddHollywood(
    this IServiceCollection services,
    Action<ActorRuntimeBuilder>? configure = null);

public sealed class ActorRuntimeBuilder
{
    public ActorRuntimeBuilder AddActor<TActor>(string name)
        where TActor : Actor;

    public ActorRuntimeBuilder AddActor<TActor, TKey>(string name)
        where TActor : Actor;
}
```

`AddHollywood` registers one `ActorSystem`, one `ActorRegistry`, and one internal `IHostedService` as singletons. It gets an optional `IActorStateStore` from DI. Actor classes do not need service registration. [Decide packages and dependencies](0009-decide-packages-and-dependencies.md) defines the package boundary.

`AddActor<TActor>` uses `TActor` as the registry key. `AddActor<TActor, TKey>` uses the unconstrained `TKey` as an application-role key. Both methods configure one actor for host start and publish its reference in `ActorRegistry`. They do not create an actor during service registration.

The hosted service starts configured actors in declaration order. It awaits construction, `PreStartAsync`, and initial recovery before it registers each reference. During startup, an actor can resolve registry actors declared earlier only. Circular startup dependencies are unsupported. Host start completes only after all configured actors are ready.

A construction, `PreStartAsync`, recovery, cancellation, duplicate-name, or duplicate-key failure stops host start. The hosted service makes one best-effort call to `ActorSystem.DisposeAsync()` and rethrows the original exception. A cleanup failure does not replace that exception.

Replace synchronous `Spawn` with asynchronous spawning:

```csharp
public Task<IActorRef> SpawnAsync(
    string name,
    Func<Actor> factory,
    CancellationToken cancellationToken = default);

public Task<IActorRef> SpawnAsync<TActor>(
    string name,
    CancellationToken cancellationToken = default)
    where TActor : Actor;

public Task<IActorRef> SpawnAsync<TActor>(
    string name,
    object?[] arguments,
    CancellationToken cancellationToken = default)
    where TActor : Actor;
```

The factory overload remains the direct-use and test API. The generic overloads are for an `ActorSystem` created by `AddHollywood`. They use `ActivatorUtilities.CreateInstance` with the application's root service provider. Direct singleton and non-disposable transient constructor injection works. The explicit argument array goes directly to the actor constructor. The retained factory, actor type, and explicit arguments remain available for restart. Each activation must return a fresh actor. During restart, `ReferenceEquals` rejects immediate reuse of the failed instance. Calling a generic overload on a directly constructed system without DI causes `InvalidOperationException`.

`SpawnAsync` reserves the actor name and completes only after construction, `PreStartAsync`, and initial recovery succeed. It then returns the reference. An initial construction, `PreStartAsync`, or recovery failure propagates the original exception without a wrapper. It returns no reference, calls `PostStopAsync` when an instance exists, discards queued messages, and releases the name. It does not duplicate the original failure through the callback. A secondary `PostStopAsync` failure is reported. Cancellation has the same cleanup and returns a cancelled task. A later spawn can retry the name.

The runtime never creates, resolves, owns, or disposes a DI scope. An actor-lifetime scope is created and resolved in `PreStartAsync` and disposed in `PostStopAsync`. A per-operation scope is created, resolved, and disposed in `ReceiveAsync`. The actor injects `IServiceScopeFactory` to do this work.

The runtime calls `PostStopAsync` after explicit stop, system shutdown, initial `PreStartAsync` or recovery failure, and before replacement. `PostStopAsync` has no token or timeout. It must complete and must not wait for actors. A hook failure does not prevent cleanup or replacement.

Use this write-once registry:

```csharp
public sealed class ActorRegistry
{
    public ActorRegistry();

    public void Register<TKey>(IActorRef actor);
    public IActorRef Get<TKey>();
    public bool TryGet<TKey>(out IActorRef actor);
}
```

A key identifies an application role and does not have to be an actor type. The registry contains only selected, long-lived references. A duplicate key causes `InvalidOperationException`. Registration rejects null and `ActorRefs.Nobody`. Missing `Get<TKey>` causes `KeyNotFoundException`. Missing `TryGet<TKey>` returns `false` and outputs `ActorRefs.Nobody`.

The registry does not own actor lifecycles. It has no wait, discovery, removal, or replacement API. An explicit stop leaves the stopped reference registered. Registered actors normally live for the host lifetime.

Minimal API handlers inject the singleton `ActorRegistry` and call `Get<TKey>` or `TryGet<TKey>`. Do not add `IRequiredActor<TKey>` or asynchronous registry waits. The host makes all configured entries available before it completes startup.

During host shutdown, the hosted service calls `ActorSystem.DisposeAsync()` once. Disposal rejects new spawns and requests actor stops in parallel. A spawn that already reserved its name completes construction, `PreStartAsync`, and recovery, returns its reference, and is then stopped. Each current message can finish. Each actor then runs `PostStopAsync` and discards pending and later messages. Host cancellation stops only the host's wait. Actor-system disposal continues. Repeated disposal remains idempotent.
