# Essential Akka.NET semantics for a local runtime

## Scope

This note covers only the required single-process behaviour. Source review used Akka.NET revision [`5fae4d6`](https://github.com/akkadotnet/akka.net/tree/5fae4d6ef82428e1debb4f68833b3cf276f06130) and Akka.Hosting revision [`7edccfa`](https://github.com/akkadotnet/Akka.Hosting/tree/7edccfaeb80c2ccbe72d20ffab00a86712f6523c).

## Semantics to keep

### ActorCell and identity

An actor reference is a stable handle to an `ActorCell`. The cell holds `Self`, the factory data, the mailbox, the dispatcher, and the current actor instance. A local reference sends to the cell and never exposes that instance. [ActorCell source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Actor/ActorCell.cs#L75-L168) [LocalActorRef source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Actor/LocalActorRef.cs#L196-L205)

Keep one stable reference and cell for each actor. Keep the mailbox and factory on the cell. Replace only the actor instance during restart.

### Tell, envelopes, mailboxes, and dispatch

`Tell` is non-blocking and uses at-most-once delivery. Direct messages keep their order for each sender and receiver pair. Akka.NET does not define one total order for concurrent senders. [delivery rules](https://getakka.net/articles/concepts/message-delivery-reliability.html#the-general-rules) [ICanTell source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Actor/ICanTell.cs#L14-L23)

The local flow is `IActorRef.Tell` → `ActorCell.SendMessage` → dispatcher enqueue → mailbox run → `ActorCell.Invoke`. `Tell` does not call actor code. [reference and cell source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Actor/ActorRef.cs#L337-L352) [dispatch source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Dispatch/AbstractDispatcher.cs#L680-L690) [mailbox run source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Dispatch/Mailbox.cs#L368-L423)

The default mailbox is unbounded and non-blocking. Its queue uses `ConcurrentQueue<Envelope>`. A scheduling gate permits only one active mailbox run. [mailbox documentation](https://getakka.net/articles/actors/mailboxes.html#unboundedmailbox) [queue source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Dispatch/MessageQueues/UnboundedMessageQueue.cs#L9-L40) [scheduling source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Dispatch/AbstractDispatcher.cs#L735-L757)

Keep one unbounded FIFO mailbox and one reader for each cell. Process one envelope at a time. A single asynchronous loop can replace Akka.NET's configurable dispatcher and scheduling gate.

### Sender

An envelope contains the message and sender. Before receive, the cell sets `Sender` from that envelope. [envelope source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Actor/Message.cs#L12-L53) [invoke source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Actor/ActorCell.DefaultMessages.cs#L58-L100)

The one-argument `Tell` uses `Self` when an actor sends the message. Outside actor processing, Akka.NET uses `NoSender`, which the local envelope changes to `DeadLetters`. [implicit sender source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Actor/ActorRef.cs#L241-L268) [normalisation source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Actor/Message.cs#L20-L30)

Keep the current sender and the implicit `Self` rule. The small runtime can use `ActorRefs.Nobody` as its no-reply sink. It does not need separate `NoSender` and `DeadLetters` references.

### Restart and Become

When receive throws, Akka.NET has already removed the envelope. It suspends normal processing and sends a failure to the supervisor. The failed message is not put back. [failure source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Actor/ActorCell.DefaultMessages.cs#L58-L100) [suspension source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Actor/ActorCell.FaultHandling.cs#L224-L248)

Restart creates a fresh actor from the original factory. The reference and mailbox remain. Queued messages continue after restart, but the failed message does not. [restart documentation](https://getakka.net/articles/concepts/supervision.html#what-restarting-means) [recreate source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Actor/ActorCell.FaultHandling.cs#L47-L90) [new instance source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Actor/ActorCell.FaultHandling.cs#L340-L354)

`Become` replaces the active receive function. It does not replace the actor, reference, or mailbox. Restart clears the behaviour stack before the constructor installs the initial behaviour. [Become documentation](https://getakka.net/articles/actors/receive-actor-api.html#becomeunbecome) [Become source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/ActorState.cs#L583-L626) [reset source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Actor/ActorCell.cs#L380-L393)

Keep the fixed restart result. Report the failure to `ActorSystem`, replace the instance, restore initial behaviour, and continue the same mailbox. The small runtime does not need a supervisor tree or restart hooks.

### Ask

`Ask<T>` creates a temporary reply reference and sends it as the sender. The request enters the same mailbox as `Tell` and gets no priority. One reply of type `T` completes the task. A wrong type faults the task. A target exception does not complete the task automatically. [Ask documentation](https://getakka.net/articles/actors/receive-actor-api.html#ask-send-and-receive-future) [Ask setup source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Actor/Futures.cs#L120-L169) [reply source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Actor/ActorRef.cs#L102-L170)

Timeout or cancellation completes the waiting task and removes the temporary registration. It does not remove the queued request or cancel actor work. The completed reply sink discards a later reply. [timeout and cancellation source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Actor/Futures.cs#L126-L169) [reply sink source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Actor/ActorRef.cs#L156-L170)

Keep one private completion sink for each ask. Keep timeout, cancellation, type checking, and first-reply completion. Do not add a real temporary actor, path, or mailbox.

### Stop

`ActorSystem.Stop` and `Context.Stop` request permanent asynchronous termination. The current message finishes, but the actor does not process later mailbox messages. Akka.NET sends pending and later messages to dead letters. The small runtime can discard them because it has no dead-letter service. [`ActorSystem.Stop` documentation](https://getakka.net/articles/actors/receive-actor-api.html#stopping-actors) [`ActorSystem.Stop` source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Actor/ActorSystem.cs#L383-L390) [mailbox cleanup source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Dispatch/Mailbox.cs#L480-L504)

Akka.NET disables message processing before it calls `PostStop`. A `PostStop` failure is reported, but termination continues. Actor names remain unavailable until termination finishes. [stop-hook documentation](https://getakka.net/articles/actors/receive-actor-api.html#stop-hook) [termination source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Actor/ActorCell.FaultHandling.cs#L277-L324) [name-reuse warning](https://getakka.net/articles/actors/receive-actor-api.html#graceful-stop)

Keep an idempotent `Running` → `Stopping` → `Stopped` transition. Let the current message finish. Run `PostStop`, discard pending and later messages, release resources, and then release the name. A later actor with that name must use a new reference. The runtime does not need `PoisonPill`, `GracefulStop`, dead letters, child propagation, or termination messages.

### Akka.Hosting

`AddAkka` registers one `ActorSystem`, one typed `ActorRegistry`, and one hosted service. Host start resolves the system and runs actor starters in order. Host stop runs coordinated shutdown. A start failure causes a best-effort stop and then returns the original failure. [registration source](https://github.com/akkadotnet/Akka.Hosting/blob/7edccfaeb80c2ccbe72d20ffab00a86712f6523c/src/Akka.Hosting/AkkaHostingExtensions.cs#L59-L95) [start sequence source](https://github.com/akkadotnet/Akka.Hosting/blob/7edccfaeb80c2ccbe72d20ffab00a86712f6523c/src/Akka.Hosting/AkkaConfigurationBuilder.cs#L508-L529) [host lifecycle source](https://github.com/akkadotnet/Akka.Hosting/blob/7edccfaeb80c2ccbe72d20ffab00a86712f6523c/src/Akka.Hosting/AkkaHostedService.cs#L40-L100)

The registry maps a type key to a top-level actor reference. Duplicate and missing keys fail unless the caller uses a `Try` method. [registry guidance](https://github.com/akkadotnet/Akka.Hosting/blob/7edccfaeb80c2ccbe72d20ffab00a86712f6523c/README.md#L164-L172) [registry source](https://github.com/akkadotnet/Akka.Hosting/blob/7edccfaeb80c2ccbe72d20ffab00a86712f6523c/src/Akka.Hosting/ActorRegistry.cs#L197-L294)

Akka.DependencyInjection does not manage dependency scopes for actors. Its guidance requires the actor to create and dispose its own scope. [DI documentation](https://getakka.net/articles/actors/dependency-injection.html#managing-lifecycle-dependencies-with-akkadependencyinjection) [DI source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/contrib/dependencyinjection/Akka.DependencyInjection/DependencyResolver.cs#L27-L41)

Keep singleton runtime and registry services. Create and register configured actors before host start completes. Stop all cells before host stop completes. Propagate start failures. Follow Akka.DependencyInjection scope ownership: each actor creates its scopes and disposes them in `PostStopAsync`.

## Not required

The runtime does not need configurable dispatchers, mailbox types, priority queues, system-message queues, actor paths, supervision trees, restart hooks, HOCON, or coordinated-shutdown phases. These parts do not change the required local rules above.

## Supplied video and example

[How Akka.NET Actors Process Messages](https://www.youtube.com/watch?v=5YSpYqcP3iA&t=353s) is a Petabridge video published on 4 June 2024. YouTube's first-party metadata, English automatic captions, and storyboards were available. The first-party description links Akka.NET, Akka.Hosting, and related videos. The user confirmed that the video contains the supplied example.

The example starts with a small `UntypedActor`. Its `OnReceive` handles strings, logs them, and increments a counter. Other messages go to `Unhandled`. It creates the actor from `Props`, either in an Akka.Hosting callback or directly with `ActorSystem.ActorOf`. The runtime diagram separates `IActorRef`, `ActorCell`, mailbox, dispatcher, retained `Props`, and actor instance. [example setup](https://www.youtube.com/watch?v=5YSpYqcP3iA&t=14s) [runtime diagram](https://www.youtube.com/watch?v=5YSpYqcP3iA&t=149s) [official ActorCell source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Actor/ActorCell.cs#L75-L168) [official Akka.Hosting example](https://github.com/akkadotnet/Akka.Hosting/blob/7edccfaeb80c2ccbe72d20ffab00a86712f6523c/README.md#L92-L135)

From 5:53, the diagram processes messages one, two, and three in order and one at a time. An empty mailbox becomes idle until new work arrives. `Tell` only queues work; its return does not mean that receive has completed. The video also describes a configurable dispatcher throughput of 30 messages for each activation. Official source shows the sequential mailbox run and rescheduling. Official configuration and dispatcher guidance set the normal throughput to 30. [video segment](https://www.youtube.com/watch?v=5YSpYqcP3iA&t=353s) [mailbox run source](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Dispatch/Mailbox.cs#L368-L423) [default configuration](https://github.com/akkadotnet/akka.net/blob/5fae4d6ef82428e1debb4f68833b3cf276f06130/src/core/Akka/Configuration/akka.conf#L320-L375) [dispatcher guidance](https://getakka.net/articles/actors/dispatchers.html#configuring-a-dispatcher)

For this map, keep stable `IActorRef` and `ActorCell` identity, one FIFO mailbox reader, queued non-blocking `Tell`, and the factory needed for restart. Narrow the video's broad FIFO wording: official rules guarantee direct order for each sender and receiver pair, while concurrent senders have no total order. [official ordering rules](https://getakka.net/articles/concepts/message-delivery-reliability.html#discussion-message-ordering) The small runtime has no shared dispatcher, so it does not need the 30-message batch or a system-message queue. The video does not demonstrate `Sender`, `Become`, or `Ask`. It mentions retained `Props` for restart and shows actor creation with Akka.Hosting, but it does not cover their full semantics. The official findings above remain the basis for those properties.

## Follow-up decisions now clear

1. Use one unbounded FIFO channel and one reader per `ActorCell`. Do not build a dispatcher abstraction.
2. Use `ActorRefs.Nobody` for absent senders. Let completed ask sinks discard late replies. Do not build a dead-letter service.
3. Make cancellation stop only the `Ask<T>` wait. Do not treat it as actor-work cancellation.
4. Let each actor create its own DI scopes. Call `PostStopAsync` before restart so the actor can dispose them.
5. Define the host shutdown queue rule next. Akka.NET shutdown does not decide whether this smaller runtime must drain or discard queued messages.
