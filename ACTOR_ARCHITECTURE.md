# Actor runtime architecture

## Document status

This document explains the accepted architecture for the local actor runtime and its optional monitoring package.

The runtime has not been implemented. This document is a design guide, not an implementation report.

The package division, dependencies, signal contracts, and exact acceptance scenarios are final.

## Purpose

Build an educational but functional actor runtime for C# on .NET 10.

The runtime keeps essential local Akka.NET semantics. It does not copy distributed or advanced functions.

The runtime must provide:

- Local actor identity and serial message processing.
- `Tell` and one-response `Ask<T>`.
- Stable references across restart.
- Explicit snapshot persistence.
- .NET Hosting and dependency injection (DI).
- Predictable stop and shutdown behaviour.
- Optional OpenTelemetry-compatible actor traces and metrics.
- Optional correlated runtime logs during Hosting use.
- Trace-context and baggage propagation across local mailboxes.

## Scope

The runtime and monitoring boundary operate in one process.

They do not include:

- Cluster operation, remoting, discovery, or carrier serialisation.
- Parent and child actors, actor paths, actor selection, routers, stash, watch, timers, or dead letters.
- Durable mailboxes, guaranteed delivery, configurable supervision, event sourcing, or storage provisioning.
- Middleware, health checks, exporters, collectors, dashboards, or backend configuration.
- Send activities, lifecycle activities, or root receive activities.
- Actor filters, message filters, dynamic reload, or post-creation monitoring activation.
- Live-actor, stopped-actor, or mailbox-depth metrics.
- Message payloads or message `ToString()` values in any signal.
- A separate `ReceiveActor` class, receive predicates, `ReceiveAny`, runtime `Type` receive overloads, or behaviour stacks.

This runtime is not a general replacement for Akka.NET.

## Architectural overview

The architecture uses a small public interface and a deeper internal implementation.

```mermaid
flowchart LR
    Config[HollywoodConfigurationBuilder] -->|Selects factory| System[ActorSystem]
    App[Application code] --> System
    App --> Registry[ActorRegistry]
    Registry --> Ref[IActorRef]
    Ref -->|Delegate send entry| Cell[Selected ActorCell]
    System --> Cell
    Cell --> Mailbox[Mailbox]
    Cell --> Actor[Current Actor instance]
    Cell --> Store[IActorStateStore]
    Monitoring[Hollywood.Monitoring] -->|WithMonitoring| Config
    Monitoring --> MonCell[MonitoringActorCell]
    MonCell --> Sources[Hollywood ActivitySource and Meter]
    MonCell --> Logger[ILogger of ActorSystem]
    OTel[OpenTelemetry builders] -->|Subscribe only| Sources
    Hosted[Internal IHostedService] --> System
    Hosted --> Registry
    DI[Application IServiceProvider] --> Config
```

### Public modules

| Module | Function |
|---|---|
| `Actor` | Registers typed handlers and defines behaviour replacement, lifecycle hooks, self-stop, and cleanup. |
| `IActorRef` | Sends messages without exposing the actor instance. |
| `ActorSystem` | Creates one configured runtime, owns cells, reports failures, and shuts down. |
| `HollywoodConfigurationBuilder` | Records state, failure, Hosting, and monitoring configuration before system creation. |
| `ActorRegistry` | Publishes selected references under typed role keys. |
| `SnapshotActor` and `IActorStateStore` | Define explicit snapshot persistence and its storage seam. |
| `HollywoodHostingExtensions` | Registers the runtime and records host-configured actors. |
| `HollywoodMonitoring` | Activates monitoring and subscribes OpenTelemetry trace and metric builders. |

### Internal modules

| Module | Function |
|---|---|
| `ActorCellFactory` | Selects one immutable normal or monitoring cell implementation for a system. |
| `ActorCell` | Owns one actor identity, mailbox, loop, sender, and current instance. |
| `MonitoringActorCell` | Reuses the cell state machine and owns monitoring boundaries. |
| `ActorInvocation` | Holds valid awaited actor work and suppresses detached inherited context after invalidation. |
| `Mailbox` and normal `Envelope` | Supply the allocation-free normal queue path. |
| Monitoring envelope and carrier | Hold optional `ActivityContext`, baggage, and enabled mailbox timing. |
| Local actor reference | Delegates envelope creation, enqueue, and ask-reply creation to its selected cell. |
| Ask reply reference | Settles one ask and ends its optional ask activity. |
| Hosted service | Connects host start and stop to `ActorSystem`. |

All cells, factories, envelopes, carriers, reply references, and signal operations stay internal.

## Public interface

`Hollywood` owns core, registry, snapshot, and shared configuration interfaces. `Hollywood.Hosting` and `Hollywood.Monitoring` own their extensions.

The following blocks show interface signatures only. They are not complete C# declarations.

### Core actor interface

```csharp
public abstract class Actor
{
    protected Actor();

    protected IActorRef Self { get; }
    protected IActorRef Sender { get; }

    protected virtual ValueTask PreStartAsync(
        CancellationToken cancellationToken)
        => ValueTask.CompletedTask;

    protected void Receive<T>(Action<T> handler);
    protected void ReceiveAsync<T>(Func<T, ValueTask> handler);

    protected void Become(Action configure);
    protected void Stop();
    protected void Unhandled(object message);

    protected virtual ValueTask PostStopAsync()
        => ValueTask.CompletedTask;
}

public interface IActorRef
{
    string Name { get; }

    void Tell(object message);
    void Tell(object message, IActorRef sender);

    Task<T> Ask<T>(
        object message,
        CancellationToken cancellationToken);
}

public static class ActorRefs
{
    public static IActorRef Nobody { get; }
}
```

### Actor system interface

```csharp
public sealed record ActorFailure(
    string ActorName,
    Type ActorType,
    Type? MessageType,
    Exception Exception);

public sealed class HollywoodConfigurationBuilder
{
    internal HollywoodConfigurationBuilder();

    public HollywoodConfigurationBuilder WithStateStore(
        IActorStateStore stateStore);

    public HollywoodConfigurationBuilder WithFailureHandler(
        Action<ActorFailure> handler);
}

public sealed class ActorSystem : IAsyncDisposable
{
    internal ActorSystem(/* immutable runtime configuration */);

    public static ActorSystem Create(
        Action<HollywoodConfigurationBuilder>? configure = null);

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

    public Task StopAsync(
        IActorRef actor,
        CancellationToken cancellationToken = default);

    public ValueTask DisposeAsync();
}
```

The builder constructor is internal. It has no public `Build` operation. Repeated state-store and failure-handler calls replace the previous value.

`ActorSystem.Create` runs the callback, freezes one immutable configuration, and creates the system. A callback exception propagates unchanged and creates no system.

The factory overload is the direct-use and test interface. The generic overload remains in `Hollywood`.

Hosting supplies an internal activation delegate that uses `ActivatorUtilities`. A direct system has no activation delegate. Its generic overload fails with `InvalidOperationException`.

`ActorSystem` operations are thread-safe. A spawn after disposal throws `ObjectDisposedException`.

The optional callback reports post-readiness and secondary cleanup failures. It runs synchronously. The runtime ignores callback exceptions.

### Actor registry interface

```csharp
public sealed class ActorRegistry
{
    public ActorRegistry();

    public void Register<TKey>(IActorRef actor);
    public IActorRef Get<TKey>();
    public bool TryGet<TKey>(out IActorRef actor);
}
```

`TKey` has no actor-type constraint. It identifies an application role.

### Snapshot interface

```csharp
public abstract class SnapshotActor : Actor
{
    protected ValueTask SaveAsync(
        object snapshot,
        CancellationToken cancellationToken = default);

    protected abstract ValueTask RestoreAsync(
        object snapshot,
        CancellationToken cancellationToken);
}

public abstract record SnapshotResult
{
    private SnapshotResult() { }

    public sealed record Found : SnapshotResult
    {
        public Found(object snapshot) =>
            Snapshot = snapshot
                ?? throw new ArgumentNullException(nameof(snapshot));

        public object Snapshot { get; }
    }

    public sealed record NotFound : SnapshotResult;
}

public interface IActorStateStore
{
    ValueTask<SnapshotResult> LoadAsync(
        string key,
        CancellationToken cancellationToken = default);

    ValueTask SaveAsync(
        string key,
        object snapshot,
        CancellationToken cancellationToken = default);
}
```

### Hosting interface

```csharp
namespace Hollywood.Hosting;

public static class HollywoodHostingExtensions
{
    public static IServiceCollection AddHollywood(
        this IServiceCollection services,
        Action<HollywoodConfigurationBuilder>? configure = null);

    public static HollywoodConfigurationBuilder AddActor<TActor>(
        this HollywoodConfigurationBuilder configuration,
        string name)
        where TActor : Actor;

    public static HollywoodConfigurationBuilder AddActor<TActor, TKey>(
        this HollywoodConfigurationBuilder configuration,
        string name)
        where TActor : Actor;
}
```

`AddHollywood` runs its callback before it registers services. A callback exception propagates unchanged and adds no partial registrations.

### Monitoring interface

```csharp
namespace Hollywood.Monitoring;

public static class HollywoodMonitoring
{
    public const string SourceName = "Hollywood";

    public static HollywoodConfigurationBuilder WithMonitoring(
        this HollywoodConfigurationBuilder configuration);

    public static TracerProviderBuilder AddHollywoodInstrumentation(
        this TracerProviderBuilder builder);

    public static MeterProviderBuilder AddHollywoodInstrumentation(
        this MeterProviderBuilder builder);
}
```

`WithMonitoring` has no callback or options. It is idempotent. A null extension target throws `ArgumentNullException`.

The subscription extensions call standard `AddSource` and `AddMeter`. They do not activate runtime monitoring or configure logging or exporters.

The internal builder seam is:

```csharp
internal void SetActorCellFactory(
    Func<IServiceProvider?, ActorCellFactory> factory);
```

`Hollywood` grants friend access to `Hollywood.Hosting` and `Hollywood.Monitoring`. No reverse friend access exists.

## Core invariants

### Identity

Each spawn creates one actor identity.

One identity has:

- One stable `ActorCell`.
- One stable `IActorRef`.
- One required name.
- One mailbox.
- One retained factory description.
- At most one current actor instance.

A restart replaces only the actor instance. It does not replace the cell, reference, name, or mailbox.

Reference equality identifies one spawn.

A completed stop releases the name. A later spawn with that name creates a new identity and a new reference.

An old reference remains stopped. It never redirects to the new identity.

### Actor names

A name cannot be:

- `null`.
- Empty.
- Only whitespace.
- Padded with leading or trailing whitespace.
- `$nobody`.

All other text is valid.

Name identity uses `StringComparer.Ordinal`. `Ticker` and `ticker` are different identities. `IActorRef.Name` preserves the supplied spelling.

The system reserves a name before it runs factory work. A duplicate spawn fails with `InvalidOperationException`. Factory equality does not affect this rule.

`ActorSystem` has no public lookup by name.

### Actor references

An actor reference is opaque. It does not expose the actor instance.

A local reference delegates envelope creation, enqueue, and ask-reply creation to its selected cell. This boundary lets the monitoring cell observe sends without changing the normal cell.

`ActorCell` stores `Self` and the current `Sender`. `Actor` exposes both values through protected getters. The actor cannot access its cell.

`Self` is valid during construction and runtime-owned actor work. It remains stable for the spawn.

`Sender` returns the cell's envelope sender only when the current active invocation belongs to that cell and processes a message. It returns `ActorRefs.Nobody` at all other times.

`ActorRefs.Nobody` is one non-null singleton. Its name is `$nobody`. It discards valid messages.

The runtime does not use `null` to represent no sender.

### Mailbox and ordering

Each cell owns one internal mailbox.

The mailbox wraps one unbounded `Channel<Envelope>`. It does not expose the channel reader or writer.

The mailbox interface contains only the operations needed to:

- Enqueue.
- Wait.
- Take.
- Complete.
- Discard.

The mailbox has one reader. The actor processes one envelope at a time.

The mailbox is first-in, first-out (FIFO). Delivery order is guaranteed for each sender and receiver pair. Concurrent senders have no total order.

Delivery is at most once.

An unbounded mailbox can use increasing memory when producers exceed actor throughput. This is an accepted first-version limit.

## Message flow

### `Tell`

`Tell` does not accept a null message. The two-argument overload does not accept a null sender. It then queues an envelope.

`Tell` does not:

- Call actor code.
- Wait for message processing.
- Confirm delivery.
- Confirm successful handling.

```mermaid
sequenceDiagram
    participant Caller
    participant Ref as IActorRef
    participant Mailbox
    participant Cell as ActorCell loop
    participant Instance as Actor

    Caller->>Ref: Tell(message, sender)
    Ref->>Mailbox: Enqueue Envelope
    Ref-->>Caller: Return
    Cell->>Mailbox: Take next Envelope
    Cell->>Instance: Await selected handler
    Instance-->>Cell: Complete or throw
```

Every envelope contains a non-null sender. The two-argument overload uses the supplied sender. The one-argument overload resolves its sender before it queues the envelope.

A monitored send captures its effective `ActivityContext` and `Baggage` before enqueue. It creates no send activity.

`ActorCell` opens one internal `ActorInvocation` before runtime-owned actor work. The invocation identifies the current cell. One-argument `Tell` uses that cell's `Self` while the invocation is active. It uses `Nobody` outside actor work.

`ActorInvocation` uses `AsyncLocal` because awaited behaviour can resume on another thread. The cell invalidates the invocation when awaited work ends.

Invalid detached work suppresses inherited activity, carrier, baggage, and implicit sender. It cannot extend a receive activity or use mutating actor operations. No public `ActorContext` exists.

### Behaviour

The actor constructor registers the initial handler set. `Receive<T>` registers one synchronous handler. `ReceiveAsync<T>` registers one asynchronous handler. The cell awaits an asynchronous handler before it selects the next message.

A handler matches when its registered type is assignable from the message runtime type. The runtime checks handlers in registration order. The first compatible handler handles the message. It does not prefer the most specific type.

Direct handler registration is valid only during actor construction. Handler registration is also valid inside the configuration action supplied to `Become`. A registration at another time throws `InvalidOperationException`.

One handler set cannot register the same type twice. A duplicate type throws `InvalidOperationException`. An unconditional `Receive<object>` or `ReceiveAsync<object>` handler must be last. A later registration throws `InvalidOperationException`. A null handler throws `ArgumentNullException`.

`Become(Action)` builds and replaces the complete handler set for later messages. It does not affect the current message. It does not accept a null configuration action.

`Become` is valid during construction, `PreStartAsync`, `RestoreAsync`, and message processing. A call during `PostStopAsync` has no effect. A detached call throws `InvalidOperationException`.

`Stop` is valid only during message processing. It is a non-blocking request. The actor finishes the current message, selects no later message, and then runs `PostStopAsync`. A call outside message processing throws `InvalidOperationException`, except a call during `PostStopAsync` has no effect.

There is no separate `ReceiveActor` class. There are no receive predicates, `ReceiveAny`, runtime `Type` receive overloads, boolean-returning handlers, behaviour stacks, or `Unbecome`.

The runtime calls `Unhandled` automatically when no handler matches. Explicit `Unhandled` uses the same path and only its first call applies.

When monitoring logging is active, `Unhandled` writes the fixed Hosting warning. Otherwise it uses `Trace.TraceWarning`.

The warning contains actor name, actor type, and message type. It excludes payload and sender. `Unhandled` does not throw, restart, or call the failure callback.

### Observability

`ActorFailure` keeps its existing actor name, actor type, optional message type, and original exception. Monitoring does not change this public contract.

The message type is present for behaviour and snapshot-save failures. It is absent for lifecycle and actor-loop failures. A replacement-construction failure uses the last actor type.

Initial construction, `PreStartAsync`, and recovery failures return through `SpawnAsync`. Monitoring does not duplicate them. A secondary cleanup failure remains reportable.

#### Activation and sources

Package installation alone uses the normal cell. It changes no runtime behaviour. OpenTelemetry subscription without `WithMonitoring` is also inert.

`WithMonitoring` selects one immutable `MonitoringActorCell` factory before system creation. Every spawn uses it. A restart keeps that cell, its mailbox, reference, and pending carriers.

One process-wide `ActivitySource` and one process-wide `Meter` use the name `Hollywood`. Both use the `Hollywood.Monitoring` package version.

The normal `ActorCell` has no monitoring condition, carrier, or allocation. `MonitoringActorCell` owns its envelopes, carriers, sources, logger integration, and fixed signal behaviour.

#### Carrier and sampling

A monitoring envelope can carry one complete `ActivityContext` and one baggage snapshot. Hollywood preserves trace identifiers, flags, trace state, and remote-parent state.

A send captures `Baggage.Current` even without an activity. During valid actor work, it uses `Activity.Current` first and the incoming carrier second.

When the OpenTelemetry software development kit (SDK) omits a receive activity, Hollywood preserves the incoming carrier. A non-recording activity remains the effective carrier.

Hollywood does not own sampling. It does not serialise carriers or use text-map propagation, headers, links, or `messaging.*` attributes.

Lifecycle code captures only the activity and baggage current at its send call. Hollywood does not attach lifecycle work to an actor carrier.

#### Receive activity

| Property | Contract |
|---|---|
| Name | `hollywood.actor.receive` |
| Kind | `ActivityKind.Consumer` |
| Parent | Valid carried `ActivityContext` |
| Start | Immediately before handler selection |
| End | After awaited processing and synchronous reporting |
| Attributes | `hollywood.actor.name`, `hollywood.actor.type`, `hollywood.message.type`, `hollywood.sender.name` |

Use `$ask` as the sender name for an ask envelope. Use `Type.FullName`, or `Type.Name` when `FullName` is absent.

A receive without a valid parent creates no activity. Hollywood does not create a root receive activity. Mailbox wait remains outside the activity.

Hollywood restores carried baggage for awaited processing. It restores the prior activity and baggage after processing.

Handled and unhandled outcomes keep `ActivityStatusCode.Unset`. A failure sets `Error` and the selected `error.type`.

Hollywood adds no status description or exception event. It records no payload, message text, exception message, or stack trace on an activity.

Failure logging and the failure callback run while the receive activity remains current. The activity ends before restart or stop work.

#### Ask activity

| Property | Contract |
|---|---|
| Name | `hollywood.actor.ask` |
| Kind | `ActivityKind.Internal` |
| Parent | Effective caller context; a root ask is permitted |
| Start | Before ask reply creation and enqueue |
| End | First response, cancellation, or wrong response type |
| Attributes | `hollywood.actor.name`, `hollywood.message.type`, `hollywood.ask.response.type` |

The ask envelope carries the ask activity context when the SDK creates one. Otherwise it carries the prior effective caller context.

Hollywood restores the caller's `Activity.Current` after enqueue. It keeps the ask activity open internally until settlement.

An already-cancelled token creates no ask activity, reply reference, envelope, or monitoring record. Later responses create no telemetry.

An ask to a monitored stopping or stopped local reference creates an ask activity and waits for cancellation. `ActorRefs.Nobody` creates no activity.

A valid response keeps status `Unset`. Cancellation uses `Error` and `System.OperationCanceledException`. A wrong type uses `Error` and `System.InvalidCastException`.

Ask and receive outcomes settle independently. Hollywood creates no send, restart, stop, or other lifecycle activity.

#### Metrics

| Name | Instrument | Unit | Dimensions |
|---|---|---|---|
| `hollywood.actor.message.processed` | `Counter<long>` | `{message}` | `hollywood.actor.type`, `hollywood.message.type` |
| `hollywood.actor.message.failed` | `Counter<long>` | `{message}` | `hollywood.actor.type`, `hollywood.message.type`, `error.type` |
| `hollywood.actor.message.unhandled` | `Counter<long>` | `{message}` | `hollywood.actor.type`, `hollywood.message.type` |
| `hollywood.actor.restart` | `Counter<long>` | `{restart}` | `hollywood.actor.type`, `error.type` |
| `hollywood.actor.message.processing.duration` | `Histogram<double>` | `s` | `hollywood.actor.type`, `hollywood.message.type` |
| `hollywood.actor.message.mailbox.wait.duration` | `Histogram<double>` | `s` | `hollywood.actor.type`, `hollywood.message.type` |

All type values use the same fully qualified type-name rule. Metrics never use actor name, sender, stop reason, failure action, or outcome dimensions.

A selected envelope produces one processed count after its terminal outcome. A discarded envelope produces no message measurement.

A message failure increments even when stop prevents restart. Construction, start, recovery, cleanup, and actor-loop failures do not increment the failed-message counter.

Processing duration starts before handler selection. It includes awaited actor work, logging, and callback time. Mailbox wait starts before successful enqueue and ends at lifecycle-gate selection.

Durations use fractional seconds from the monotonic `Stopwatch` clock. Restart increments only after replacement construction, start, and recovery succeed.

A disabled instrument creates no tags, timestamp state, or measurement. Duration enablement is fixed at operation start. Counter enablement is checked at the event.

The first version has no live-actor, stopped-actor, or mailbox-depth metric.

#### Structured runtime logs

| Event | Level | Body | Exception |
|---|---|---|---|
| `EventId(1000, "ActorFailure")` | `Error` | `Actor failure.` | Original exception |
| `EventId(1001, "UnhandledMessage")` | `Warning` | `Actor message was unhandled.` | None |

A failure record contains actor name, actor type, optional message type, `hollywood.actor.failure.action`, and `error.type`. Actions are `restart`, `stop`, and `continue`.

An unhandled record contains actor name, actor type, and message type. It has no exception. Log type values use the fully qualified type-name rule.

Hosting writes each reportable failure once before the unchanged callback. It does not log the original spawn failure. It ignores logger and callback exceptions.

Standard provider correlation reads `Activity.Current`. Hollywood adds no custom trace identifier fields.

Direct systems have no runtime monitoring logger. They retain callbacks and `Trace` fallbacks. Hosting uses `ILogger<ActorSystem>` or `NullLogger<ActorSystem>`.

Logger filters can suppress a record. Hollywood does not create a trace fallback for a filtered record.

#### Privacy and fast paths

Hollywood never records message payloads or calls message `ToString()`. It does not copy baggage into signals.

A failure record attaches the original exception. The application controls provider-owned exception redaction.

Actor name appears only in permitted activity and log fields. Sender name appears only on receive activities. Metrics contain only the listed dimensions.

When no signal needs data, monitoring creates no tags, timestamps, activities, measurements, structured log state, or monitoring envelope.

## Lifecycle state machine

The cell has only three shared lifecycle states:

```mermaid
stateDiagram-v2
    [*] --> Accepting: Name reserved
    Accepting --> Stopping: Stop or system shutdown wins gate
    Stopping --> Stopped: Final cleanup and name release
    Stopped --> [*]
```

Construction, recovery, waiting, processing, restart, and final cleanup are loop-owned phases. They are not extra shared states.

`Tell` queues while the cell is `Accepting`. This includes construction, recovery, waiting, processing, and restart. Stop changes the cell to `Stopping` and closes the mailbox writer.

A small cell gate orders stop against selection of the next envelope.

### Gate rule

If message selection wins first, that selected message can finish.

If stop wins first, the loop must not select another message.

This rule prevents a message from starting after stop while still allowing the current message to finish.

An outer guard prevents the loop from ending while the cell is `Accepting`. After a successful spawn, an unexpected runtime exception produces one `ActorFailure`. Before readiness, the same exception returns through `SpawnAsync` without a duplicate report. The cell stops permanently, runs cleanup, discards pending messages, and releases its name. It does not attempt restart because the loop itself failed.

### Spawn and initial recovery

```mermaid
sequenceDiagram
    participant Caller
    participant System as ActorSystem
    participant Cell as ActorCell
    participant Instance as Actor
    participant Store as IActorStateStore

    Caller->>System: SpawnAsync(name, factory)
    System->>System: Validate and reserve name
    System->>Cell: Create cell and reference
    Cell->>Instance: Create fresh instance
    Cell->>Instance: PreStartAsync(token)
    opt Actor is SnapshotActor
        Cell->>Store: LoadAsync(exact name)
        Store-->>Cell: Found or NotFound
        opt Found
            Cell->>Instance: RestoreAsync(snapshot)
        end
    end
    Cell-->>System: Ready
    System-->>Caller: Stable IActorRef
```

`SpawnAsync` completes only when construction, `PreStartAsync`, and initial recovery succeed.

The cell activates the retained factory inside a runtime invocation. Every factory invocation must return a new actor instance. A null result causes `InvalidOperationException`. During restart, `ReferenceEquals` rejects immediate reuse of the failed instance.

`PreStartAsync` runs after construction and before snapshot load. It can call `Become` to replace the constructor-registered handler set. A restart runs it on the fresh replacement before recovery.

`Tell` can queue through `Self` during construction, `PreStartAsync`, and recovery. The loop does not process normal messages until recovery completes.

If construction, `PreStartAsync`, or initial recovery fails:

1. Preserve the original exception.
2. Call `PostStopAsync` when an actor instance exists.
3. Continue cleanup if the hook fails.
4. Discard queued messages.
5. Release internal resources.
6. Release the name.
7. Return the original failure to the caller.

No reference is returned.

Cancellation follows the same cleanup. The returned task is cancelled.

A later call can retry the name.

The initial construction, `PreStartAsync`, or recovery failure does not call the failure callback. A secondary `PostStopAsync` failure does call it without replacing the original spawn exception.

### Normal message processing

The loop performs this sequence:

1. Wait for an envelope.
2. Use the gate to select it.
3. Set the cell's `Sender` from the envelope.
4. Open an `ActorInvocation` for the cell.
5. Select and await the first compatible handler, or call `Unhandled`.
6. Invalidate the invocation.
7. Reset `Sender` to `Nobody`.
8. Select the next envelope.

The loop never invokes two behaviours for one cell at the same time.

### Restart

Every exception from a synchronous or asynchronous message handler, including `OperationCanceledException`, fails the current message. The runtime reports the original exception and does not retry the failed message.

```mermaid
sequenceDiagram
    participant System as ActorSystem
    participant Cell as ActorCell
    participant Old as Failed actor instance
    participant New as Replacement instance
    participant Store as IActorStateStore

    Cell->>System: Report behaviour failure
    Cell->>Old: PostStopAsync()
    Note over Cell,Old: Hook failure does not block replacement
    Cell->>New: Create fresh instance from retained factory data
    Cell->>New: PreStartAsync(token)
    opt New is SnapshotActor
        Cell->>Store: LoadAsync(exact name)
        Store-->>Cell: Last valid snapshot or NotFound
        opt Found
            Cell->>New: RestoreAsync(snapshot)
        end
    end
    Cell->>Cell: Continue the same mailbox
```

A restart keeps:

- The cell.
- The actor reference.
- The name.
- The mailbox.
- Pending envelopes.

A restart creates a new actor and uses the handler set that its constructor registers. `RestoreAsync` can call `Become` to select restored behaviour.

Mutable state from the failed instance is lost. A valid snapshot can restore confirmed state.

A stop during failed-instance cleanup prevents replacement creation.

A stop during replacement `PreStartAsync`, `LoadAsync`, or `RestoreAsync` cancels that operation's token. Stop waits for the operation to return.

A successful replacement permits later failures to restart without a count, time window, limit, delay, or backoff.

A replacement-construction or `PreStartAsync` failure reports the original exception and permanently stops the actor identity. It does not retry creation. It calls `PostStopAsync` when an instance exists, discards pending messages, releases the name, and leaves the reference stopped.

A replacement-recovery failure reports the original exception and calls `PostStopAsync` on the replacement. It then performs the same permanent stop. The snapshot remains. A later spawn with the released name creates a new identity and can try recovery again.

A `PostStopAsync` failure produces a separate report. It does not block replacement or final cleanup. A stop that already won the lifecycle gate prevents replacement after any current-message failure.

Keep the restart decision in one private `ShouldRestart(ActorFailure)` function. The first version returns true for every failed message while the cell accepts messages. Do not add a public policy, strategy interface, failure counter, exception mapping, or configurable supervision.

### Explicit stop

`StopAsync` is idempotent.

```mermaid
sequenceDiagram
    participant Caller
    participant System as ActorSystem
    participant Cell as ActorCell
    participant Instance as Actor
    participant Mailbox

    Caller->>System: StopAsync(reference)
    System->>Cell: Request stop
    Cell->>Cell: Accepting to Stopping
    Cell->>Mailbox: Close writer
    opt A message was already selected
        Cell->>Instance: Await current behaviour
    end
    Cell->>Instance: PostStopAsync()
    Cell->>Mailbox: Discard pending messages
    Cell->>Cell: Stopping to Stopped
    Cell->>System: Release name
    System-->>Caller: Stop complete
```

Cancellation stops only the caller's wait. It does not cancel cleanup.

Stopping `Nobody` or an already stopped local reference completes immediately.

A null reference causes `ArgumentNullException`. A foreign reference causes `ArgumentException`.

An actor must use its protected `Stop()` method for self-stop. `ActorSystem.StopAsync(Self)` throws `InvalidOperationException` when the actor calls it during an active message. This validation prevents a self-deadlock.

A `PostStopAsync` failure calls the failure callback, or writes an error when no callback exists. Cleanup continues.

`PostStopAsync` has no cancellation token or runtime timeout. It must finish and must not wait for actor messages. A cancelled host wait does not cancel cleanup.

Stored snapshots remain after stop.

### System shutdown

`DisposeAsync` performs this sequence:

1. Prevent new spawns.
2. Collect all cells.
3. Include cells that reserved names before shutdown began.
4. Let each reserved spawn finish construction, `PreStartAsync`, and recovery.
5. Return its ready reference to the existing `SpawnAsync` caller.
6. Request all cells to stop in parallel.
7. Let an already selected message finish in each cell.
8. Run `PostStopAsync` for each current instance.
9. Discard pending messages.
10. Wait for every cell to stop and release its name.

A spawn that starts after shutdown begins fails. Repeated disposal is idempotent.

## `Ask<T>`

`Ask<T>` is a one-response exchange. It does not accept a null request.

Each ask creates one private reply reference. The request enters the target mailbox with that reference as `Sender`. It has the same mailbox priority as `Tell`.

```mermaid
sequenceDiagram
    participant Caller
    participant Target as Target IActorRef
    participant Mailbox
    participant Cell as ActorCell loop
    participant Instance as Actor
    participant Reply as Private reply reference

    Caller->>Target: Ask<T>(request, token)
    Target->>Mailbox: Enqueue Envelope(request, Reply)
    Target-->>Caller: Return Task<T>
    Cell->>Mailbox: Take request Envelope
    Cell->>Instance: Await selected handler
    Instance->>Reply: Tell(response)
    Reply-->>Caller: Settle Task<T>
    Instance->>Reply: Optional later response
    Reply-->>Instance: Discard
```

The first response settles the task.

- A response assignable to `T` completes the task.
- Another response type faults the task with `InvalidCastException`.
- Later responses are discarded.

The runtime has no special failure response. Applications can define result types for expected failures.

### Ask cancellation

An already cancelled token returns a cancelled task and prevents message queuing.

Later cancellation stops only the wait. It does not:

- Remove queued work.
- Cancel actor work.
- Stop the target actor.

The first response or cancellation event wins. The reply reference discards a response after cancellation.

The `CancellationToken` argument is mandatory. The interface has no timeout parameter and no default timeout. Callers can use `CancellationTokenSource.CancelAfter`.

An ask to `Nobody`, a stopping reference, or a stopped reference is discarded. Its task waits for cancellation. It waits without a limit when its token cannot cancel.

An actor failure and restart do not complete the ask.

### Stream responses

`IAsyncEnumerable<TItem>` and `ChannelReader<TItem>` are ordinary response objects.

The runtime does not:

- Enumerate them.
- Buffer them.
- Cancel them.
- Complete them.
- Dispose them.
- Connect them to SSE.

The caller and application stream implementation own the stream lifecycle.

## Snapshot persistence

### Ownership

An actor opts in by deriving from `SnapshotActor`.

The actor decides:

- The snapshot shape.
- When to save.
- How to apply a restored object.
- Whether restored state selects another behaviour.

A snapshot must be immutable. It contains no pending messages and no event history.

The runtime has no serialiser. The application storage adapter owns serialisation.

`SaveAsync` does not accept a null snapshot. The runtime does not accept a null result from `LoadAsync`. `SnapshotResult.NotFound` is the only absent value.

One `IActorStateStore` belongs to one actor system.

Spawning a `SnapshotActor` without a configured store fails with `InvalidOperationException`.

### Storage key

The runtime passes the exact actor name to `IActorStateStore`.

The reference and storage key keep the supplied spelling. `Ticker` and `ticker` use different identities and different keys.

An application adapter can add a namespace or encode the key for its storage system. The runtime does not normalise or encode it.

### Recovery

The runtime creates the actor instance before recovery.

It loads a snapshot:

- Before the first normal message.
- After each restart.

`SnapshotResult.NotFound` keeps construction state and the constructor-registered handler set.

`SnapshotResult.Found` calls `RestoreAsync` before normal processing. `RestoreAsync` can update state and call `Become`.

The actor validates the restored object. It throws `InvalidDataException` for an incompatible type or value.

Load, deserialisation, and restore exceptions are recovery failures. The store keeps the incompatible snapshot.

An initial recovery failure returns through `SpawnAsync`. A restart recovery failure reports the exception, cleans up the replacement, and permanently stops the actor identity without retry.

### Save

`SaveAsync` is valid only during message processing. Calls during construction, `PreStartAsync`, recovery, `PostStopAsync`, or detached work throw `InvalidOperationException`.

Actor code must await one save before it starts another save.

A successful save atomically replaces the current snapshot for the key. A later load can obtain that value.

A failed save leaves the last confirmed snapshot unchanged.

The store can accept cancellation before commit. It must report success after commit, even when cancellation follows the commit.

A failed or cancelled save fails the current message. It causes restart from the last valid snapshot. This rule applies even when actor code catches the storage exception.

One message produces one failed-message report. Its first failed save takes precedence if the behaviour later throws another exception. The runtime does not create `AggregateException` or report that later behaviour exception.

A successful save remains valid if later work in the same message fails.

Stop does not cancel an active save. It waits for the current message. A save failure during stop is reported, but no replacement starts.

### State-store concurrency

The adapter must support concurrent operations for different keys.

The contract has one current snapshot for each key. It has no:

- Snapshot history.
- Metadata.
- Selection criteria.
- Delete operation.
- Event journal.
- In-memory outage buffer.
- Storage retry policy.

## Hosting

### Registration

```csharp
builder.Services.AddHollywood(configuration =>
{
    configuration
        .WithMonitoring()
        .AddActor<SessionManagerActor, SessionManagerKey>(
            "session-manager")
        .AddActor<HealthActor>("health");
});
```

`IActorStateStore` and monitoring are optional. Configure a state store through `WithStateStore`. Only snapshot actors require it.

`AddHollywood` registers these singletons:

- One `ActorSystem`.
- One `ActorRegistry`.
- One internal `IHostedService`.

The shared configuration builder records declarations. It does not create actors during service registration.

When monitoring is active, Hosting resolves `ILogger<ActorSystem>` from the root provider. It uses `NullLogger<ActorSystem>` when no logger service exists.

Applications configure OpenTelemetry Logging through `ILoggingBuilder.AddOpenTelemetry`. Hollywood supplies no logging extension.

### Host start

The hosted service:

1. Resolves the actor system and registry.
2. Spawns configured actors in declaration order.
3. Awaits construction, `PreStartAsync`, and initial recovery for each actor.
4. Registers each ready reference.
5. Completes only when all configured actors are ready.

A constructor or `PreStartAsync` can resolve only registry actors declared earlier. Circular startup dependencies are not supported. The registry does not wait for later declarations.

`AddActor<TActor>` uses `TActor` as the registry key.

`AddActor<TActor, TKey>` uses `TKey` as an application-role key.

A start failure can come from:

- Construction.
- `PreStartAsync`.
- Initial recovery.
- Cancellation.
- A duplicate actor name.
- A duplicate registry key.

The first failure stops host startup. The hosted service makes one best-effort call to `ActorSystem.DisposeAsync`. It then returns the original failure. Cleanup failure does not replace it.

### Host stop

The hosted service calls `ActorSystem.DisposeAsync` once.

Host stop waits for all actors. Cancellation stops only the host's wait. Actor-system disposal continues.

### Why the hosted service exists

The hosted service gives actor startup and shutdown an awaited place in the host lifecycle.

Without it:

- `AddActor` declarations would have no automatic start point.
- Initial recovery could not block host startup.
- A configured actor failure could not fail host startup reliably.
- Actor shutdown would not be part of the host stop sequence.

The hosted service is internal. Application code does not resolve it.

## Dependency injection

### Actor construction

The generic `SpawnAsync<TActor>` uses:

```csharp
ActivatorUtilities.CreateInstance
```

It uses the application's root service provider. The actor class does not need `AddTransient<TActor>` registration.

Registered dependencies can fill constructor parameters. An actor can receive singleton and non-disposable transient dependencies directly. Explicit arguments fill the remaining parameters.

```csharp
var actor = await actorSystem.SpawnAsync<ReportActor>(
    "report-42",
    [reportId],
    cancellationToken);
```

The system retains the actor type and explicit arguments for restart. Every activation must produce a fresh actor instance.

### Scope ownership

The runtime follows Akka.DependencyInjection scope ownership. It does not create or dispose DI scopes.

Do not inject a scoped resource directly from the root provider into a long-lived actor. Inject `IServiceScopeFactory` or an application factory instead.

An actor-lifetime dependency uses a scope created after construction:

```csharp
public sealed record RunReport;

public sealed class ReportActor : Actor
{
    private readonly IServiceScopeFactory _scopes;
    private AsyncServiceScope? _scope;
    private ReportService? _reports;

    public ReportActor(IServiceScopeFactory scopes)
    {
        _scopes = scopes;
        Receive<RunReport>(_ =>
        {
            // Use _reports while the actor is active.
        });
    }

    protected override ValueTask PreStartAsync(
        CancellationToken cancellationToken)
    {
        _scope = _scopes.CreateAsyncScope();
        _reports = _scope.Value.ServiceProvider
            .GetRequiredService<ReportService>();

        return ValueTask.CompletedTask;
    }

    protected override async ValueTask PostStopAsync()
    {
        if (_scope is { } scope)
            await scope.DisposeAsync();
    }
}
```

If service resolution in `PreStartAsync` fails, the runtime calls `PostStopAsync` on the existing actor instance. A replacement instance creates a new scope.

A dependency needed for only one message uses `CreateAsyncScope` and `await using` inside a `ReceiveAsync<T>` handler. This pattern suits short-lived database connections. `PostStopAsync` does not own that per-message scope.

`PostStopAsync` runs:

- After explicit stop.
- During system shutdown.
- After initial `PreStartAsync` or recovery failure when an instance exists.
- Before restart replaces a failed instance.

## Actor registry

`ActorRegistry` is a write-once role index. It is not an inventory of every actor.

```mermaid
flowchart LR
    Key1[SessionManagerKey] --> Ref1[session-manager IActorRef]
    Key2[HealthActor type] --> Ref2[health IActorRef]
```

A key can be:

- The actor type.
- A marker type.
- Another type that identifies an application role.

A duplicate key causes `InvalidOperationException`.

Registration rejects `null` and `ActorRefs.Nobody`.

A missing `Get<TKey>` causes `KeyNotFoundException`.

A missing `TryGet<TKey>` returns `false` and outputs `ActorRefs.Nobody`.

The registry has no:

- Asynchronous wait.
- Discovery.
- Removal.
- Replacement.
- Actor lifecycle ownership.

An explicit stop leaves the stopped reference in the registry. Registered actors should normally live for the host lifetime.

### Use from application code

Application code injects the singleton registry.

```csharp
public sealed class SessionGateway(ActorRegistry actors)
{
    public void Send(object message)
    {
        actors.Get<SessionManagerKey>().Tell(message);
    }
}
```

Do not add `IRequiredActor<TKey>`. Direct registry use is the accepted smaller interface.

## Example actor

```csharp
public sealed record Increment;
public sealed record ReadCount;

public sealed class CounterActor : Actor
{
    private int _count;

    public CounterActor()
    {
        Receive<Increment>(_ => _count++);
        Receive<ReadCount>(_ => Sender.Tell(_count));
    }
}
```

Direct use:

```csharp
await using var system = ActorSystem.Create();

var counter = await system.SpawnAsync(
    "counter",
    () => new CounterActor());

counter.Tell(new Increment());

using var timeout = new CancellationTokenSource(
    TimeSpan.FromSeconds(2));

var count = await counter.Ask<int>(
    new ReadCount(),
    timeout.Token);

await system.StopAsync(counter);
```

## Example snapshot actor

```csharp
public sealed record CounterSnapshot(int Count);

public sealed class DurableCounterActor : SnapshotActor
{
    private int _count;

    public DurableCounterActor()
    {
        ReceiveAsync<Increment>(async _ =>
        {
            _count++;
            await SaveAsync(new CounterSnapshot(_count));
        });
        Receive<ReadCount>(_ => Sender.Tell(_count));
    }

    protected override ValueTask RestoreAsync(
        object snapshot,
        CancellationToken cancellationToken)
    {
        if (snapshot is not CounterSnapshot value)
        {
            throw new InvalidDataException(
                "The counter snapshot has an incompatible type.");
        }

        _count = value.Count;
        return ValueTask.CompletedTask;
    }
}
```

The storage adapter decides how to serialise `CounterSnapshot`.

## Failure rules

The following rules are final:

- Initial factory exceptions propagate without a wrapper.
- A null factory result causes `InvalidOperationException`.
- Every factory invocation must return a fresh actor instance.
- Initial `PreStartAsync` and recovery exceptions propagate without a wrapper.
- Failed initial spawn releases the name.
- The failure callback does not duplicate an initial spawn exception.
- Every behaviour exception fails the current message.
- A failed message is not retried.
- A failed or cancelled snapshot save starts restart unless stop already won the gate.
- The first failed save takes precedence over a later behaviour exception in the same message.
- Successful replacements have no restart limit or backoff.
- A replacement construction, `PreStartAsync`, or recovery failure permanently stops the actor identity.
- An incompatible snapshot causes `InvalidDataException` during recovery.
- `PostStopAsync` failure does not block cleanup or replacement.
- `Unhandled` writes one warning and does not cause restart.
- Host start returns the original configured-actor failure.
- Monitoring writes a failure record before the unchanged callback.
- Message failure reporting remains inside the current receive activity.
- Restart increments only after replacement readiness succeeds.
- The first version has no configurable supervision.

## Packages and dependencies

Publish `Hollywood`, `Hollywood.Hosting`, and `Hollywood.Monitoring` for `net10.0`. Publish all three with one version.

`Hollywood` has no `PackageReference`. It owns the runtime, shared configuration, snapshots, registry, and normal fast path.

`Hollywood.Hosting` depends on exact-version `Hollywood` and `Microsoft.Extensions.Hosting.Abstractions` version `10.0.0`.

`Hollywood.Monitoring` depends on exact-version `Hollywood`, `OpenTelemetry` version `1.17.0`, and `Microsoft.Extensions.Logging.Abstractions` version `10.0.0`.

`Hollywood.Monitoring` does not depend on `Hollywood.Hosting`. No package references ASP.NET Core, a storage SDK, or an exporter.

### Acceptance

[Define exact acceptance scenarios](.wayfinder/issues/0010-define-exact-acceptance-scenarios.md) defines core runtime acceptance.

[Define observability acceptance scenarios](.wayfinder/issues/0020-define-observability-acceptance-scenarios.md) defines monitoring acceptance.

The monitoring suite covers activities, propagation, metrics, logs, activation, lifecycle races, privacy, allocation fast paths, and packed artefacts.

Do not treat the examples in this document as the final acceptance suite.

## Implementation guidance

### Preserve module depth

Keep the public interface small.

Put lifecycle races, mailbox coordination, restart, and cleanup inside `ActorCell`. Do not make callers coordinate these operations.

Keep `Mailbox` narrow. Do not expose `ChannelReader`, `ChannelWriter`, or lifecycle state.

Keep storage variation behind `IActorStateStore`. Do not add a storage SDK to the runtime.

Keep Hosting lifecycle work inside the internal hosted service. Do not require applications to call start or shutdown helpers.

### Concurrency ownership

Use one asynchronous loop as the owner of actor phases.

Use the cell gate only for the race between stop and selecting the next envelope.

Do not add:

- A dispatcher abstraction.
- A shared thread scheduler.
- Message batches.
- More shared lifecycle states.
- Locks around actor state.

### Required implementation checks

The implementation must check at least these invariants:

- No cell processes two messages at once.
- Synchronous and asynchronous typed handlers use compatible-type matching and registration order.
- The cell awaits an asynchronous handler before it selects the next message.
- One handler set rejects duplicate registered types and registrations after `Receive<object>` or `ReceiveAsync<object>`.
- Handler registration is available only during construction or a `Become` configuration action.
- A message without a compatible handler calls `Unhandled` automatically.
- Every envelope contains a non-null sender.
- One-argument `Tell` uses `Self` only during an active `ActorInvocation`.
- Stop cannot start after the next message and also cancel that selected message.
- `ActorSystem.StopAsync(Self)` cannot deadlock the active actor.
- A completed stop releases its name exactly once.
- A stale cell cannot remove a replacement cell's name.
- Restart keeps the reference and mailbox.
- `PreStartAsync` and initial recovery finish before `SpawnAsync` returns.
- A shutdown lets an already reserved spawn become ready and return its reference before stopping it.
- A failed initial spawn returns no reference and releases its name.
- `PostStopAsync` runs before restart replacement.
- Host start does not complete before configured `PreStartAsync` and recovery.
- Host shutdown waits for all cells unless its wait is cancelled.
- Ask accepts one response and discards later responses.
- Ask cancellation does not cancel actor work.
- A failed save restarts from the last confirmed snapshot.
- One failed message produces one failed-message report.
- Stop prevents replacement after a current-message failure.
- Repeated successful restarts have no limit.
- Replacement construction, `PreStartAsync`, and recovery failure stop the identity and release its name.
- An unexpected loop failure cannot leave a cell accepting messages without a reader.
- A failure callback exception does not change runtime behaviour.
- Initial spawn failures do not also call the failure callback.
- `Unhandled` writes one warning without the message payload.
- Package-only and subscription-only states select the normal cell and emit no actor signals.
- A receive uses the exact parent context and restores prior activity and baggage.
- Sampling omission preserves the effective incoming carrier.
- Ask settlement ends one activity on the first response, cancellation, or wrong type.
- Every metric uses its exact type, unit, and allowed dimensions.
- Discarded envelopes emit no message measurement.
- Failure and unhandled records use fixed identifiers, bodies, fields, and ordering.
- Selected-message signals end before restart work. Restart counts only successful readiness.
- A hostile-data message cannot leak payload, baggage, or unapproved values into signals.
- Normal and dormant fast paths allocate no additional monitoring bytes.
- Packed artefacts contain the exact public surfaces, friend access, versions, and dependencies.

The core suite is [Define exact acceptance scenarios](.wayfinder/issues/0010-define-exact-acceptance-scenarios.md).

The monitoring suite is [Define observability acceptance scenarios](.wayfinder/issues/0020-define-observability-acceptance-scenarios.md).

## Sources and precedence

Closed Wayfinder resolution comments contain the settled detailed rules. A later resolution supersedes an earlier one only when it says so.

[Decide packages and dependencies](.wayfinder/issues/0009-decide-packages-and-dependencies.md) records the core package boundary.

[Specify OpenTelemetry-compatible actor observability](.wayfinder/issues/0013-specify-opentelemetry-compatible-actor-observability.md) records the monitoring destination and decision index.

Keep this guide, `SPEC.md`, `ACTOR_STRUCTURE.md`, `CONTEXT.md`, and the accepted ADR aligned. Use research and prototype assets only as support.

Primary repository sources:

- [Domain glossary](CONTEXT.md)
- [Build a minimum local actor runtime](docs/adr/0001-build-minimum-local-actor-runtime.md)
- [Specify a minimum local actor runtime](.wayfinder/issues/0001-specify-minimum-local-actor-runtime.md)
- [Research the essential Akka.NET semantics](.wayfinder/issues/0002-research-essential-akka-net-semantics.md)
- [Define the public runtime contract](.wayfinder/issues/0003-define-public-runtime-contract.md)
- [Validate the ActorCell state machine](.wayfinder/issues/0004-validate-actorcell-state-machine.md)
- [Define Ask and streaming interoperability](.wayfinder/issues/0005-define-ask-and-streaming.md)
- [Define explicit snapshot persistence](.wayfinder/issues/0006-define-explicit-snapshot-persistence.md)
- [Define Hosting, DI, and ActorRegistry](.wayfinder/issues/0007-define-hosting-di-and-actorregistry.md)
- [Define failures, observability, and restart extension](.wayfinder/issues/0008-define-failures-observability-and-restart-extension.md)
- [Essential Akka.NET semantics for a local runtime](docs/research/akka-net-essential-semantics.md)
- [Akka.NET OpenTelemetry-compatible observability](docs/research/akka-net-opentelemetry-observability.md)
- [Akka.NET ReceiveActor type matching](docs/research/akka-net-receiveactor-matching.md)
- [ActorCell state-machine prototype](docs/prototypes/actorcell-state-machine/README.md)
- [Research OpenTelemetry actor semantic conventions](.wayfinder/issues/0014-research-opentelemetry-actor-semantic-conventions.md)
- [Prototype MonitoringActorCell substitution](.wayfinder/issues/0015-prototype-monitoring-actorcell-substitution.md)
- [Define the monitoring package and activation contract](.wayfinder/issues/0016-define-monitoring-package-and-activation-contract.md)
- [Define actor tracing and context propagation](.wayfinder/issues/0017-define-actor-tracing-and-context-propagation.md)
- [Define actor metrics and correlated logs](.wayfinder/issues/0018-define-actor-metrics-and-correlated-logs.md)
- [Define monitoring configuration and filtering](.wayfinder/issues/0019-define-monitoring-configuration-and-filtering.md)
- [Define observability acceptance scenarios](.wayfinder/issues/0020-define-observability-acceptance-scenarios.md)
- [MonitoringActorCell substitution prototype](docs/prototypes/monitoring-actorcell-substitution/README.md)
