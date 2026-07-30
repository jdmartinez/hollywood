---
id: WF-0009
title: Decide packages and dependencies
status: closed
labels:
  - wayfinder:grilling
assignee: jdmartinez
parent: "[Specify a minimum local actor runtime](0001-specify-minimum-local-actor-runtime.md)"
blocked_by:
  - "[Define explicit snapshot persistence](0006-define-explicit-snapshot-persistence.md)"
  - "[Define Hosting, DI, and ActorRegistry](0007-define-hosting-di-and-actorregistry.md)"
---

## Question

How must the project divide the runtime and Hosting integration into packages? Which dependencies are necessary for .NET 10? An application that does not use ASP.NET Core must not receive unnecessary Hosting dependencies. No package can depend on a storage SDK.

## Resolution comments

Publish two `net10.0` packages named `Hollywood` and `Hollywood.Hosting`. Use the namespaces `Hollywood` and `Hollywood.Hosting`. Publish both packages with the same version. The `Hollywood.Hosting` package must depend on that exact version of `Hollywood` because the integration uses an internal activation seam.

`Hollywood` owns `Actor`, `IActorRef`, `ActorRefs`, `ActorSystem`, `ActorFailure`, `ActorRegistry`, `SnapshotActor`, `SnapshotResult`, and `IActorStateStore`. It also owns these generic overloads:

```csharp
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

The package has no `PackageReference`. It uses only APIs in `Microsoft.NETCore.App` for .NET 10. It has no Hosting, DI, ASP.NET Core, OpenTelemetry, or storage SDK dependency.

A directly constructed `ActorSystem` has no activation delegate. Its generic `SpawnAsync<TActor>` overloads throw `InvalidOperationException`. The factory overload remains available without Hosting.

`Hollywood.Hosting` supplies one internal activation delegate when it creates `ActorSystem`. The delegate uses `ActivatorUtilities.CreateInstance` with the application's root service provider. Direct singleton and non-disposable transient constructor injection works. `ActorSystem` retains the actor type and explicit arguments so that restart can use the same activation. Every activation must return a fresh actor.

The runtime never owns DI scopes. Actor-lifetime scopes are created and resolved in `PreStartAsync` and disposed in `PostStopAsync`. Per-operation scopes are created, resolved, and disposed in `ReceiveAsync`.

Use `InternalsVisibleTo("Hollywood.Hosting")` for this integration. Do not add a public resolver, factory interface, `Props`, or system-extension mechanism.

`Hollywood.Hosting` owns the public Hosting API:

```csharp
namespace Hollywood.Hosting;

public static class HollywoodHostingExtensions
{
    public static IServiceCollection AddHollywood(
        this IServiceCollection services,
        Action<ActorRuntimeBuilder>? configure = null);
}

public sealed class ActorRuntimeBuilder
{
    public ActorRuntimeBuilder AddActor<TActor>(string name)
        where TActor : Actor;

    public ActorRuntimeBuilder AddActor<TActor, TKey>(string name)
        where TActor : Actor;
}
```

`AddHollywood()` supports a host that uses only dynamic spawning. The optional builder records host-configured actors in declaration order. It does not create actors during service registration. During startup, each actor can resolve registry actors declared earlier only. Circular startup dependencies are unsupported. The package keeps the hosted service and recorded declarations internal.

`Hollywood.Hosting` has one direct external `PackageReference`: `Microsoft.Extensions.Hosting.Abstractions` version `10.0.0`. That dependency supplies `IHostedService` and transitively supplies the DI and logging abstractions. Do not add direct references to `Microsoft.Extensions.Hosting`, `Microsoft.Extensions.DependencyInjection`, or their abstraction packages. Do not add a `FrameworkReference` to `Microsoft.AspNetCore.App`.

`Hollywood.Hosting` depends on `Hollywood`. No package depends on a storage SDK. The application owns each `IActorStateStore` adapter and its storage dependencies.
