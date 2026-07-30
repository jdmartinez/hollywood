#nullable enable

using System.Collections.Concurrent;
using System.Threading.Channels;

namespace ActorCellStateMachinePrototype;

internal sealed record CellHooks(
    Action<ActorCellMachine> Create,
    Func<ValueTask> Recover,
    Func<string, ValueTask> Receive,
    Func<ValueTask> PostStop,
    Func<ValueTask> DisposeScope)
{
    public static CellHooks CreateDefault(Func<string, ValueTask>? receive = null) => new(
        _ => { },
        () => ValueTask.CompletedTask,
        receive ?? (_ => ValueTask.CompletedTask),
        () => ValueTask.CompletedTask,
        () => ValueTask.CompletedTask);
}
