#nullable enable

using System.Collections.Concurrent;

namespace Hollywood;

/// <summary>
/// Owns local actors and their lifecycle.
/// </summary>
public sealed class ActorSystem : IAsyncDisposable
{
    private readonly ActorCellFactory _actorCellFactory;
    private readonly ConcurrentDictionary<string, ActorCell> _cells =
        new(StringComparer.Ordinal);
    private readonly object _gate = new();
    private Task? _disposeTask;
    private bool _isDisposed;

    internal ActorSystem(ActorCellFactory actorCellFactory)
    {
        _actorCellFactory = actorCellFactory;
    }

    /// <summary>
    /// Creates a direct actor system.
    /// </summary>
    /// <param name="configure">The optional configuration action.</param>
    /// <returns>The actor system.</returns>
    public static ActorSystem Create(
        Action<HollywoodConfigurationBuilder>? configure = null)
    {
        var configuration = new HollywoodConfigurationBuilder();
        configure?.Invoke(configuration);
        return new ActorSystem(configuration.ActorCellFactory);
    }

    /// <summary>
    /// Spawns one actor with a retained factory.
    /// </summary>
    /// <param name="name">The actor name.</param>
    /// <param name="factory">The actor factory.</param>
    /// <param name="cancellationToken">The startup cancellation token.</param>
    /// <returns>The ready actor reference.</returns>
    public async Task<IActorRef> SpawnAsync(
        string name,
        Func<Actor> factory,
        CancellationToken cancellationToken = default)
    {
        ValidateName(name);
        ArgumentNullException.ThrowIfNull(factory);

        ActorCell cell;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            cell = _actorCellFactory(name, factory, Remove);
            if (!_cells.TryAdd(name, cell))
            {
                throw new InvalidOperationException(
                    $"An actor named '{name}' already exists.");
            }
        }

        try
        {
            return await cell.StartAsync(cancellationToken);
        }
        catch
        {
            await cell.StopAsync();
            throw;
        }
    }

    /// <summary>
    /// Stops all actors and releases runtime resources.
    /// </summary>
    /// <returns>The asynchronous operation.</returns>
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
            || string.Equals(name, ActorRefs.Nobody.Name, StringComparison.Ordinal))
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
