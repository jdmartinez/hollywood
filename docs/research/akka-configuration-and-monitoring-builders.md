# Akka.NET configuration and monitoring builders

## Question

**¿Cómo lo tiene Akka?**

Akka.NET uses three separate layers. Akka.NET core constructs the `ActorSystem`. Akka.Hosting composes hosting and activation. Phobos adds commercial actor observability.

This note uses Akka.NET source revision [`d5993ab`](https://github.com/akkadotnet/akka.net/tree/d5993abe5ab4429ba5620ca7a662ce9f09b887ac) and Akka.Hosting revision [`7edccfa`](https://github.com/akkadotnet/Akka.Hosting/tree/7edccfaeb80c2ccbe72d20ffab00a86712f6523c). Phobos evidence comes from first-party Petabridge documentation.

## Akka.NET core

`ActorSystemSetup` is an immutable collection of concrete `Setup` subclasses. `WithSetup` and `And` add or replace one entry by its concrete type. `Setup.And` starts the same composition from one `Setup`. [`ActorSystemSetup.cs`](https://github.com/akkadotnet/akka.net/blob/d5993abe5ab4429ba5620ca7a662ce9f09b887ac/src/core/Akka/Actor/Setup/ActorSystemSetup.cs#L17-L90)

`BootstrapSetup` is one `Setup` subclass. It carries optional HOCON `Config` and optional `ProviderSelection`. Its fluent methods are `WithConfig`, `WithConfigFallback`, and `WithActorRefProvider`. [`ActorSystem.cs`](https://github.com/akkadotnet/akka.net/blob/d5993abe5ab4429ba5620ca7a662ce9f09b887ac/src/core/Akka/Actor/ActorSystem.cs#L96-L153)

`BootstrapSetup` does **not** define `WithSetup`. `ActorSystemSetup` defines `WithSetup`. A `BootstrapSetup` uses the inherited `Setup.And` method to compose another setup. [`ActorSystemSetup.cs`](https://github.com/akkadotnet/akka.net/blob/d5993abe5ab4429ba5620ca7a662ce9f09b887ac/src/core/Akka/Actor/Setup/ActorSystemSetup.cs#L22-L34) [`ActorSystemSetup.WithSetup`](https://github.com/akkadotnet/akka.net/blob/d5993abe5ab4429ba5620ca7a662ce9f09b887ac/src/core/Akka/Actor/Setup/ActorSystemSetup.cs#L67-L90)

`ActorSystem.Create` has four public forms: name only, name plus `Config`, name plus `BootstrapSetup`, and name plus `ActorSystemSetup`. Each form starts the system before it returns. [`ActorSystem.Create`](https://github.com/akkadotnet/akka.net/blob/d5993abe5ab4429ba5620ca7a662ce9f09b887ac/src/core/Akka/Actor/ActorSystem.cs#L228-L289)

Akka.NET uses `Setup` subclasses as typed start-up inputs. Current examples include `SerializationSetup`, `DependencyResolverSetup`, and `LogFilterSetup`. [`SerializationSetup`](https://github.com/akkadotnet/akka.net/blob/d5993abe5ab4429ba5620ca7a662ce9f09b887ac/src/core/Akka/Serialization/SerializationSetup.cs#L17-L37) [`DependencyResolverSetup`](https://github.com/akkadotnet/akka.net/blob/d5993abe5ab4429ba5620ca7a662ce9f09b887ac/src/contrib/dependencyinjection/Akka.DependencyInjection/DependencyResolverSetup.cs#L45-L81) [`LogFilterSetup`](https://github.com/akkadotnet/akka.net/blob/d5993abe5ab4429ba5620ca7a662ce9f09b887ac/src/core/Akka/Event/LogFilter.cs#L267-L284)

Core telemetry is limited. The optional `akka.actor.telemetry.enabled` switch publishes local actor start, stop, and restart events. Core states that mailbox size and message-processing rates require Phobos. [`Settings.EmitActorTelemetry`](https://github.com/akkadotnet/akka.net/blob/d5993abe5ab4429ba5620ca7a662ce9f09b887ac/src/core/Akka/Actor/Settings.cs#L305-L314) [`IActorTelemetryEvent`](https://github.com/akkadotnet/akka.net/blob/d5993abe5ab4429ba5620ca7a662ce9f09b887ac/src/core/Akka/Actor/ActorTelemetry.cs#L14-L23)

## Akka.Hosting

`AddAkka` accepts an `Action<AkkaConfigurationBuilder>` or an `Action<AkkaConfigurationBuilder, IServiceProvider>`. It registers one builder and one hosted service. [`AddAkka`](https://github.com/akkadotnet/Akka.Hosting/blob/7edccfaeb80c2ccbe72d20ffab00a86712f6523c/src/Akka.Hosting/AkkaHostingExtensions.cs#L30-L95)

`AkkaConfigurationBuilder` is broader than an actor activation builder. It collects HOCON, provider selection, `Setup` instances, serializers, extensions, health checks, actor starters, and start-up tasks. [`AkkaConfigurationBuilder`](https://github.com/akkadotnet/Akka.Hosting/blob/7edccfaeb80c2ccbe72d20ffab00a86712f6523c/src/Akka.Hosting/AkkaConfigurationBuilder.cs#L85-L167)

At resolution time, Akka.Hosting creates `DependencyResolverSetup`, `BootstrapSetup`, and optional setups. It then calls `ActorSystem.Create(name, actorSystemSetup)`. [`ActorSystemFactory`](https://github.com/akkadotnet/Akka.Hosting/blob/7edccfaeb80c2ccbe72d20ffab00a86712f6523c/src/Akka.Hosting/AkkaConfigurationBuilder.cs#L443-L499)

`WithActors` records callbacks that run once to create actors after system construction. Some overloads expose the Akka dependency resolver. [`WithActors`](https://github.com/akkadotnet/Akka.Hosting/blob/7edccfaeb80c2ccbe72d20ffab00a86712f6523c/src/Akka.Hosting/AkkaHostingExtensions.cs#L232-L283)

The hosted service resolves the system, runs builder start-up, and uses `CoordinatedShutdown` during host stop. [`AkkaHostedService`](https://github.com/akkadotnet/Akka.Hosting/blob/7edccfaeb80c2ccbe72d20ffab00a86712f6523c/src/Akka.Hosting/AkkaHostedService.cs#L22-L92)

Akka.DependencyInjection supplies actor `Props` through `DependencyResolverSetup`. Akka.NET does not manage dependency scopes for long-lived actors. [`DependencyResolverSetup`](https://github.com/akkadotnet/akka.net/blob/d5993abe5ab4429ba5620ca7a662ce9f09b887ac/src/contrib/dependencyinjection/Akka.DependencyInjection/DependencyResolverSetup.cs#L45-L81) [`DependencyResolver.Props`](https://github.com/akkadotnet/akka.net/blob/d5993abe5ab4429ba5620ca7a662ce9f09b887ac/src/contrib/dependencyinjection/Akka.DependencyInjection/DependencyResolver.cs#L27-L76)

Akka.Hosting bridges Akka log events to the host `ILoggerFactory` through `ConfigureLoggers` and `LoggerFactoryLogger`. Its separate `AddAkkaTraceCorrelation` extension configures OpenTelemetry log correlation before exporters. [`LoggingExtensions`](https://github.com/akkadotnet/Akka.Hosting/blob/7edccfaeb80c2ccbe72d20ffab00a86712f6523c/src/Akka.Hosting/LoggingExtensions.cs#L15-L64) [`AddAkkaTraceCorrelation`](https://github.com/akkadotnet/Akka.Hosting/blob/7edccfaeb80c2ccbe72d20ffab00a86712f6523c/src/Akka.Hosting/AkkaOpenTelemetryExtensions.cs#L15-L52)

## Phobos

Phobos is a Petabridge product. It is not Akka.NET core or Akka.Hosting. Akka.NET describes it as commercial observability for actor message handling, persistence, and cluster communication. [`Akka.Streams tracing guide`](https://github.com/akkadotnet/akka.net/blob/d5993abe5ab4429ba5620ca7a662ce9f09b887ac/docs/articles/streams/stream-tracing.md#L113-L120)

With Akka.Hosting, Phobos adds `WithPhobos(...)` as an extension on `AkkaConfigurationBuilder`. This method selects the Akka run mode and accepts optional Phobos configuration. [`WithPhobos` API](https://phobos.petabridge.com/api/Phobos.Hosting.PhobosHostingExtensions.html#Phobos_Hosting_PhobosHostingExtensions_WithPhobos_Akka_Hosting_AkkaConfigurationBuilder_Phobos_Hosting_AkkaRunMode_System_Action_Phobos_Actor_Configuration_PhobosConfigBuilder__)

Without Akka.Hosting, `PhobosSetup : Setup` carries typed Phobos configuration. `BootstrapSetup.WithActorRefProvider(PhobosProviderSelection.*)` activates the required provider. [`Phobos configuration`](https://phobos.petabridge.com/articles/configuration.html#modern-approach-phobossetup-with-phobosconfigbuilder) [`PhobosSetup` API](https://phobos.petabridge.com/api/Phobos.Actor.PhobosSetup.html)

Phobos activation has two separate operations. `WithPhobos` activates actor instrumentation. `AddPhobosInstrumentation()` subscribes OpenTelemetry tracing and metrics builders to Phobos signals. The official hosted example uses both. [`Phobos.Hosting example`](https://phobos.petabridge.com/articles/configuration.html#use-phoboshosting)

## Recommendation for Hollywood

Keep `ActorRuntimeBuilder`. Do not add `HollywoodConfigurationBuilder` now.

Hollywood currently needs hosted lifecycle, DI-backed actor activation, and ordered actor declarations. `ActorRuntimeBuilder` names that smaller responsibility. Akka.NET needs `AkkaConfigurationBuilder` because it also composes HOCON, providers, arbitrary `Setup` subclasses, serializers, extensions, health checks, logging, and cluster modules.

Add `WithMonitoring` as an extension on `ActorRuntimeBuilder` only when a monitoring package exists. Let it activate Hollywood runtime instrumentation. Keep OpenTelemetry SDK and exporter registration separate, as Phobos separates `WithPhobos` from `AddPhobosInstrumentation()`.

Introduce a core setup model only when at least two independent, pre-construction runtime modules need typed composition outside Hosting. At that point, use a small immutable setup collection. Do not rename the activation builder to obtain that capability.
