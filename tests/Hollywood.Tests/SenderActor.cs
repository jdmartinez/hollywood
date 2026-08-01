#nullable enable

namespace Hollywood.Tests;

internal sealed class SenderActor : Actor
{
    private readonly SenderProbe _probe;

    public SenderActor(SenderProbe probe)
    {
        _probe = probe;
        _probe.ConstructorSender = Sender;
        Receive<string>(Handle);
    }

    protected override ValueTask PreStartAsync(CancellationToken cancellationToken)
    {
        _probe.StartupSender = Sender;
        return ValueTask.CompletedTask;
    }

    protected override ValueTask PostStopAsync()
    {
        _probe.CleanupSender = Sender;
        return ValueTask.CompletedTask;
    }

    private void Handle(string message)
    {
        switch (message)
        {
            case "implicit":
                _probe.ImplicitSenderValue = Sender;
                _probe.ImplicitSender.TrySetResult();
                break;
            case "outside":
                _probe.OutsideSenderValue = Sender;
                _probe.OutsideSender.TrySetResult();
                break;
            case "detached":
                _probe.DetachedSenderValue = Sender;
                _probe.DetachedSender.TrySetResult();
                break;
        }
    }
}
