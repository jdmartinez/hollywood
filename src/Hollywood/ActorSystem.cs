#nullable enable

using System.Collections.Concurrent;

namespace Hollywood;

/// <summary>
/// An actor system owns local actors and their lifecycle.
/// </summary>
public sealed class ActorSystem : IAsyncDisposable
{
    private readonly ActorCellFactory _actorCellFactory;
    private readonly ConcurrentDictionary<string, ActorCell> _cells =
        new(StringComparer.Ordinal);
    private readonly Lock _gate = new();
    private Task? _disposeTask;
    private bool _isDisposed;

    internal ActorSystem(ActorCellFactory actorCellFactory)
    {
        _actorCellFactory = actorCellFactory;
    }

    /// <summary>
    /// Creates a direct actor system.
    /// </summary>
    /// <returns>The operation returns a new actor system.</returns>
    public static ActorSystem Create() => Create(configure: null);

    /// <summary>
    /// Creates a configured direct actor system.
    /// </summary>
    /// <param name="configure">The optional configuration callback.</param>
    /// <returns>The operation returns a new actor system.</returns>
    public static ActorSystem Create(
        Action<HollywoodConfigurationBuilder>? configure)
    {
        var configuration = new HollywoodConfigurationBuilder();
        configure?.Invoke(configuration);
        var failureHandler = configuration.FailureHandler;

        return new ActorSystem(
            (name, factory, stopped) => new ActorCell(
                name,
                factory,
                stopped,
                failureHandler));
    }

    /// <summary>
    /// Spawns one actor with a retained factory.
    /// </summary>
    /// <param name="name">The caller supplies this actor name.</param>
    /// <param name="factory">The system retains this actor factory.</param>
    /// <param name="cancellationToken">The caller can cancel the spawn wait.</param>
    /// <returns>The operation returns the ready actor reference.</returns>
    public Task<IActorRef> SpawnAsync(
        string name,
        Func<Actor> factory,
        CancellationToken cancellationToken = default)
    {
        ValidateName(name);
        ArgumentNullException.ThrowIfNull(factory);

        Task<IActorRef> startTask;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            var cell = _actorCellFactory(name, factory, Remove);
            cell.AttachOwner(this);
            if (!_cells.TryAdd(name, cell))
            {
                throw new InvalidOperationException(
                    $"An actor named '{name}' already exists.");
            }

            startTask = cell.StartAsync(cancellationToken);
        }

        return startTask;
    }

    /// <summary>
    /// Stops one actor and waits for cleanup.
    /// </summary>
    /// <param name="actor">The caller supplies the actor reference.</param>
    /// <param name="cancellationToken">The caller can cancel only the wait.</param>
    /// <returns>The operation stops the actor.</returns>
    public async Task StopAsync(
        IActorRef actor,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (ReferenceEquals(actor, ActorRefs.Nobody))
        {
            return;
        }

        if (actor is not LocalActorRef local
            || !local.Cell.BelongsTo(this))
        {
            throw new ArgumentException(
                "The actor reference does not belong to this system.",
                nameof(actor));
        }

        if (ActorInvocation.IsCurrent(local.Cell))
        {
            throw new InvalidOperationException(
                "An actor cannot await its own stop.");
        }

        await local.Cell.StopAsync().WaitAsync(cancellationToken);
    }

    /// <summary>
    /// Stops all actors and releases runtime resources.
    /// </summary>
    /// <returns>The operation stops all actors.</returns>
    public ValueTask DisposeAsync()
    {
        lock (_gate)
        {
            if (_disposeTask is null)
            {
                _isDisposed = true;
                _disposeTask = DisposeCoreAsync(_cells.Values.ToArray());
            }

            return new ValueTask(_disposeTask);
        }
    }

    private static void ValidateName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (string.IsNullOrWhiteSpace(name)
            || !string.Equals(name, name.Trim(), StringComparison.Ordinal)
            || string.Equals(name, "$nobody", StringComparison.Ordinal))
        {
            throw new ArgumentException("The actor name is invalid.", nameof(name));
        }
    }

    private static async Task DisposeCoreAsync(ActorCell[] cells)
    {
        await Task.WhenAll(cells.Select(cell => cell.StopAsync()));
    }

    private void Remove(ActorCell cell)
    {
        _cells.TryRemove(new KeyValuePair<string, ActorCell>(cell.Name, cell));
    }
}
