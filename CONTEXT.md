# Domain glossary

All terms in this file use UK English and ASD-STE100 Simplified Technical English.

## Actor

A local object that has mutable state and one active behaviour. It processes one message at a time. It registers typed message handlers during construction or behaviour replacement. It can replace its behaviour for later messages. It has protected access to `Self`, `Sender`, `Receive`, `ReceiveAsync`, `Become`, `Stop`, and `Unhandled`.

## ActorCell

A stable runtime object that owns `Self`, the current `Sender`, the mailbox, and the current actor instance. It keeps the mailbox and identity when a restart replaces the actor instance.

## Actor invocation

The valid context for one awaited actor operation. It supplies the current actor and sender during runtime-owned work. The invocation ends when that work ends. Detached work cannot use or extend it.

## Actor reference

An opaque and stable reference to an `ActorCell`. Code uses this reference to send messages without access to the actor instance. `Nobody` is a special actor reference that discards all messages.

## Behaviour

An ordered set of typed message handlers for an actor. `Become` replaces this set. It does not change the current state or identity. A restart restores the handlers that the new actor instance registers during construction.

## Typed message handler

A synchronous or asynchronous function that handles one compatible message type. The first compatible handler in registration order handles the message. A handler for a base class or interface also accepts compatible derived types. An actor reports a message as unhandled when no handler matches it.

## Ask

A message exchange that waits for one response from an actor. Every ask requires a cancellation token. Cancellation stops the wait. It does not cancel actor work.

## Ask activity

A trace activity for one `Ask<T>` operation. It starts immediately before the ask envelope is created and queued. It ends on the first response, cancellation, or wrong response type. It can start a root trace. The actor receive activity uses it as parent. Ask and receive outcomes settle independently.

## Envelope

A message together with the actor reference that sent it.

## Mailbox

A local first-in, first-out (FIFO) queue that contains the pending envelopes for one actor.

## Mailbox wait

The interval from successful enqueue until the lifecycle gate selects that envelope for processing. Discarded envelopes have no completed mailbox-wait observation.

## Message processing duration

The interval from handler selection until handled, unhandled, or failed processing and its synchronous reporting complete.

## Actor observability

The traces, metrics, and correlated failure or warning records that describe local actor operations. Trace context crosses a mailbox boundary with its envelope. Actor observability does not include exporters, dashboards, cluster operation, or remoting.

## Trace carrier

The trace context and baggage snapshot that one local send attaches to an envelope. A valid trace context permits a receive activity. Baggage alone does not permit one. Sampling can omit an activity without removing the carrier. Awaited nested sends preserve the effective carrier and baggage. Detached work cannot use an ended actor carrier.

## Receive activity

A trace activity that measures one selected message-processing operation. It starts when actor processing starts. It ends after awaited processing and synchronous reporting. It does not include mailbox wait time.

## Sampling

The OpenTelemetry software development kit (SDK) decision to record an activity. Hollywood supplies activity data. The application owns sampler configuration.

## Actor failure

An exception that the runtime observes during actor construction, start, recovery, message processing, snapshot save, stop cleanup, or the actor loop. `SpawnAsync` returns an initial construction, start, or recovery failure to its caller. The actor system reports later failures and secondary stop-cleanup failures to its configured observer. An unexpected actor-loop fault permanently stops the actor identity. Internal lifecycle phases are not part of the public failure report. A failure is an error. An unhandled message is a warning, not an actor failure.

## Processed message

A selected message whose actor processing reaches one terminal outcome. The outcome is handled, unhandled, or failed. A message discarded before selection is not a processed message.

## Unhandled message

A selected message that no handler accepts or that its handler reports through `Unhandled`. Only the first report in one invocation applies. A later handler failure replaces the pending unhandled outcome with a failed outcome.

## Message failure

An exception from the active behaviour, including `OperationCanceledException`. The runtime discards the failed message. It starts a restart unless a stop already won the lifecycle gate. One failed message produces one failure report. Its first snapshot-save failure takes precedence over a later behaviour exception. `Unhandled` is not a message failure.

## Failure action

The lifecycle decision that applies when the runtime reports an actor failure. `restart` selects replacement. `stop` selects permanent stop. `continue` lets cleanup continue without a lifecycle change.

## Restart

The replacement of a failed actor instance. The runtime calls `PostStopAsync` on the failed instance before the original factory creates a fresh instance. The factory must return a new instance for each incarnation. The runtime calls `PreStartAsync` after construction and before recovery for each incarnation. A hook failure does not prevent replacement. The actor reference and mailbox do not change. The runtime discards the failed message. The runtime permits repeated successful restarts without a limit. A replacement construction, start, or recovery failure stops the actor identity and releases its name without another retry.

## Stop

A permanent end to one actor identity. Protected `Stop` requests the current actor to stop and does not wait. An awaited `ActorSystem.StopAsync` call for the current actor throws. `PostStopAsync` has no cancellation token or timeout.

## Snapshot

An immutable and durable representation of an actor state. An actor saves a snapshot explicitly through protected `SaveAsync`. It restores its own state from a snapshot. A snapshot does not contain pending messages or an event history.

## Actor state store

A storage-independent boundary that saves and loads snapshots. An application adapter connects this boundary to its storage system and existing data model.

## Snapshot storage key

The exact actor name. The key preserves case and all accepted characters. The application adapter can add a namespace.

## ActorRegistry

A write-once typed index of selected actor references. A key type identifies an application role and does not have to be an actor type. Registered actors normally live for the life of the host. The registry does not contain every actor.

## Host-configured actor

An actor declared during host configuration. The host spawns configured actors in declaration order and publishes each ready reference through `ActorRegistry`. A declaration can depend on registry entries from earlier declarations. A key type identifies its application role. The actor type is the default key.

## Spawn

Start a new actor identity with a required name. Names use ordinal, case-sensitive identity. The system reserves the name before it calls the factory. The factory must return a fresh actor instance. Spawn completes after construction, `PreStartAsync`, and initial recovery. A failed spawn calls `PostStopAsync` when an instance exists, discards pending messages, and releases the name. During shutdown, a spawn that already reserved its name finishes and returns its reference. Shutdown then stops that actor. A spawn after a completed stop creates a new identity.

_Avoid_: Activate, `ActorOf`, create an actor.
