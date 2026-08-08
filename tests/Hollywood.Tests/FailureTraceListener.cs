#nullable enable

using System.Diagnostics;

namespace Hollywood.Tests;

internal sealed class FailureTraceListener : TraceListener
{
    public List<string> Messages { get; } = [];

    public override void Write(string? message)
    {
        if (message is not null)
        {
            Messages.Add(message);
        }
    }

    public override void WriteLine(string? message) => Write(message);

    public override void TraceEvent(
        TraceEventCache? eventCache,
        string source,
        TraceEventType eventType,
        int id,
        string? message) => Write(message);
}
