#nullable enable

internal sealed class ScenarioResult(string name)
{
    public string Name { get; } = name;
    public bool Passed { get; private set; }
    public List<string> Lines { get; } = [];

    public void Add(string line) => Lines.Add(line);
    public void AddRange(IEnumerable<string> lines) => Lines.AddRange(lines);
    public ScenarioResult Pass() { Passed = true; return this; }
    public ScenarioResult Fail(string line) { Lines.Add(line); return this; }
}
