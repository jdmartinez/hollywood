namespace Hollywood.Tests;

internal sealed class OrderedActor : Actor
{
    public OrderedActor(OrderedProbe probe)
    {
        Receive<int>(probe.ProcessAsync);
    }
}
