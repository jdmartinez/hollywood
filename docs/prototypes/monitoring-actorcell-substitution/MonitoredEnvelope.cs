#nullable enable

using System.Diagnostics;

namespace MonitoringActorCellSubstitutionPrototype;

internal sealed class MonitoredEnvelope(
    object message,
    IActorRefMachine sender,
    Carrier carrier) : Envelope(message, sender)
{
    public Carrier Carrier { get; } = carrier;
}
