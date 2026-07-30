#nullable enable

using System.Diagnostics;

namespace MonitoringActorCellSubstitutionPrototype;

internal class Envelope(object message, IActorRefMachine sender)
{
    public object Message { get; } = message;
    public IActorRefMachine Sender { get; } = sender;
}
