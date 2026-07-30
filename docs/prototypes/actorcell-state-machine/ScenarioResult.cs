#nullable enable

using ActorCellStateMachinePrototype;

internal sealed class ScenarioResult(string name)
{
    public string Name { get; } = name;
    public List<(string Action, CellSnapshot Snapshot)> Snapshots { get; } = [];
    public bool Passed { get; private set; }
    public Exception? Error { get; private set; }

    public void Capture(string action, ActorCellMachine cell) => Snapshots.Add((action, cell.Snapshot()));

    public ScenarioResult Pass()
    {
        Passed = true;
        return this;
    }

    public ScenarioResult Fail(Exception error)
    {
        Error = error;
        return this;
    }
}
