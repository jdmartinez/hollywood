# Akka.NET `ReceiveActor` type matching

## Scope

This note uses Akka.NET revision [`d5993ab`](https://github.com/akkadotnet/akka.net/tree/d5993abe5ab4429ba5620ca7a662ce9f09b887ac).

## Findings

`Receive<T>` does not require the exact runtime type. It matches when `typeof(T).IsAssignableFrom(message.GetType())` is true. Therefore, it matches these messages:

- an instance of `T`;
- an instance of a subclass of `T`;
- an instance of a type that implements `T`, when `T` is an interface.

The implementation performs this assignability test before it invokes each handler. [Matching implementation](https://github.com/akkadotnet/akka.net/blob/d5993abe5ab4429ba5620ca7a662ce9f09b887ac/src/core/Akka/Actor/ReceiveActorHandlers.cs#L90-L101) The official test confirms that an interface handler accepts implementing classes. It also confirms that handler order remains unchanged for overlapping interface and concrete-type handlers. [Interface and order test](https://github.com/akkadotnet/akka.net/blob/d5993abe5ab4429ba5620ca7a662ce9f09b887ac/src/core/Akka.Tests/Actor/ReceiveActorHandlersTests.cs#L140-L207)

## Overlapping handlers

Akka.NET checks handlers in registration order. It does not select the most specific type. The first matching handler that handles the message wins. Later handlers do not run. [Official handler-priority documentation](https://github.com/akkadotnet/akka.net/blob/d5993abe5ab4429ba5620ca7a662ce9f09b887ac/docs/articles/actors/receive-actor-api.md#L449-L460) [Ordered traversal implementation](https://github.com/akkadotnet/akka.net/blob/d5993abe5ab4429ba5620ca7a662ce9f09b887ac/src/core/Akka/Actor/ReceiveActorHandlers.cs#L93-L101)

A predicate must also return `true`. If it returns `false`, Akka.NET checks the next matching handler. [Official predicate documentation](https://github.com/akkadotnet/akka.net/blob/d5993abe5ab4429ba5620ca7a662ce9f09b887ac/docs/articles/actors/receive-actor-api.md#L462-L488)

The `Func<T, bool>` overload can return `false` after invocation. Akka.NET then checks the next matching handler. The normal `Action<T>` overload reports the message as handled after the action returns. [`Receive<T>` overloads](https://github.com/akkadotnet/akka.net/blob/d5993abe5ab4429ba5620ca7a662ce9f09b887ac/src/core/Akka/Actor/ReceiveActor.cs#L218-L317)

`ReceiveAny` runs only after no typed handler handles the message. It must be the last registered handler. Akka.NET rejects later handler registrations. [`ReceiveAny` documentation](https://github.com/akkadotnet/akka.net/blob/d5993abe5ab4429ba5620ca7a662ce9f09b887ac/docs/articles/actors/receive-actor-api.md#L497-L523) [`ReceiveAny` implementation](https://github.com/akkadotnet/akka.net/blob/d5993abe5ab4429ba5620ca7a662ce9f09b887ac/src/core/Akka/Actor/ReceiveActorHandlers.cs#L28-L38)

## Practical rule

Register concrete or otherwise narrow handlers before base-class, interface, `object`, or `ReceiveAny` handlers.
