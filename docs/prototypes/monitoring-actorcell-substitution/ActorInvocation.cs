#nullable enable

using System.Diagnostics;

namespace MonitoringActorCellSubstitutionPrototype;

internal sealed class ActorInvocation(
    LocalActorRef self,
    IActorRefMachine sender,
    ActorCell cell,
    Carrier? carrier)
{
    public LocalActorRef Self { get; } = self;
    public IActorRefMachine Sender { get; } = sender;
    public ActorCell Cell { get; } = cell;
    public Carrier? Carrier { get; } = carrier;
    public bool IsValid { get; set; } = true;
}
