#nullable enable

namespace Hollywood.Tests;

internal sealed class RecordingActor : Actor
{
    public RecordingActor(TaskCompletionSource<string> received)
    {
        Receive<string>(message => received.TrySetResult(message));
    }
}
