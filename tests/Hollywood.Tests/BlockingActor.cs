#nullable enable

namespace Hollywood.Tests;

internal sealed class BlockingActor : Actor
{
    public BlockingActor(BlockingProbe probe)
    {
        ReceiveAsync<string>(async _ =>
        {
            probe.Started.TrySetResult();
            await probe.Release.Task;
            probe.Completed.TrySetResult();
        });
    }
}
