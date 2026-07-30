#nullable enable

using System.Diagnostics;

namespace MonitoringActorCellSubstitutionPrototype;

internal sealed class ActorInstance(
    string typeName,
    Func<object, ValueTask<bool>> receive,
    Func<ValueTask>? preStart = null,
    Func<ValueTask>? recover = null,
    Func<ValueTask>? postStop = null)
{
    public string TypeName { get; } = typeName;
    public Func<object, ValueTask<bool>> Receive { get; } = receive;
    public Func<ValueTask> PreStart { get; } = preStart ?? (() => ValueTask.CompletedTask);
    public Func<ValueTask> Recover { get; } = recover ?? (() => ValueTask.CompletedTask);
    public Func<ValueTask> PostStop { get; } = postStop ?? (() => ValueTask.CompletedTask);
}
