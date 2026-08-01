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
    private readonly Activity? _entryActivity = Activity.Current;
    private Activity? _lastActivity = Activity.Current;

    public bool IsValid { get; set; } = true;

    public void SetLastActivity(Activity activity) => _lastActivity = activity;

    public bool OwnsActivity(Activity activity)
    {
        for (var current = activity; current is not null; current = current.Parent)
        {
            if (ReferenceEquals(current, _entryActivity)
                || ReferenceEquals(current, _lastActivity))
            {
                return true;
            }
        }

        return false;
    }
}
