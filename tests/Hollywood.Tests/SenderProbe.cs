#nullable enable

namespace Hollywood.Tests;

internal sealed class SenderProbe
{
    public IActorRef? ConstructorSender { get; set; }
    public IActorRef? StartupSender { get; set; }
    public IActorRef? CleanupSender { get; set; }
    public IActorRef? ImplicitSenderValue { get; set; }
    public IActorRef? OutsideSenderValue { get; set; }
    public IActorRef? DetachedSenderValue { get; set; }
    public TaskCompletionSource ImplicitSender { get; } = NewSource();
    public TaskCompletionSource OutsideSender { get; } = NewSource();
    public TaskCompletionSource DetachedSender { get; } = NewSource();

    private static TaskCompletionSource NewSource() => new(
        TaskCreationOptions.RunContinuationsAsynchronously);
}
