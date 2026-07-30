#nullable enable

using System.Collections.Concurrent;
using System.Threading.Channels;

namespace ActorCellStateMachinePrototype;

internal sealed class ActorSystemMachine : IAsyncDisposable
{
    private readonly object _gate = new();
    private readonly Dictionary<string, ActorCellMachine> _cells = new(StringComparer.OrdinalIgnoreCase);
    private bool _stopping;

    public int Count
    {
        get
        {
            lock (_gate)
                return _cells.Count;
        }
    }

    public ActorCellMachine Spawn(string name, CellHooks hooks)
    {
        ActorCellMachine cell;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_stopping, this);
            if (_cells.ContainsKey(name))
                throw new InvalidOperationException($"The actor name '{name}' is in use.");

            cell = new ActorCellMachine(name, hooks, ReleaseName);
            _cells.Add(name, cell);
        }

        cell.Start();
        return cell;
    }

    public async ValueTask DisposeAsync()
    {
        ActorCellMachine[] cells;
        lock (_gate)
        {
            if (_stopping)
            {
                cells = _cells.Values.ToArray();
            }
            else
            {
                _stopping = true;
                cells = _cells.Values.ToArray();
            }
        }

        await Task.WhenAll(cells.Select(cell => cell.StopAsync()));
    }

    private void ReleaseName(ActorCellMachine cell)
    {
        lock (_gate)
        {
            if (_cells.TryGetValue(cell.Name, out var current) && ReferenceEquals(current, cell))
                _cells.Remove(cell.Name);
        }
    }
}
