namespace Hollywood.Tests;

internal sealed class BlockingActor : Actor
{
    public BlockingActor(BlockingProbe probe)
    {
        Receive<string>(async _ =>
        {
            probe.Started.TrySetResult();
            await probe.Release.Task;
            probe.Completed.TrySetResult();
        });
    }
}
