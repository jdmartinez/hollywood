#nullable enable

namespace Hollywood.Tests;

internal sealed class OrderedActor : Actor
{
    public OrderedActor(OrderedProbe probe)
    {
        ReceiveAsync<int>(probe.ProcessAsync);
    }
}
