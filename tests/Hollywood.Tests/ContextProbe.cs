#nullable enable

using System.Diagnostics;

namespace Hollywood.Tests;

internal sealed class ContextProbe
{
    public IActorRef? ConstructorSelf { get; set; }
    public IActorRef? StartupSelf { get; set; }
    public IActorRef? MessageSelf { get; set; }
    public IActorRef? ConstructorSender { get; set; }
    public IActorRef? StartupSender { get; set; }
    public IActorRef? MessageSender { get; set; }
    public Activity? DetachedActivityValue { get; set; }
    public Exception? DetachedBecomeFailureValue { get; set; }
    public Exception? DetachedStopFailureValue { get; set; }
    public TaskCompletionSource Completed { get; } = NewSource();
    public TaskCompletionSource ReleaseDetached { get; } = NewSource();
    public TaskCompletionSource DetachedActivity { get; } = NewSource();
    public TaskCompletionSource DetachedBecomeFailure { get; } = NewSource();
    public TaskCompletionSource DetachedStopFailure { get; } = NewSource();

    private static TaskCompletionSource NewSource() => new(
        TaskCreationOptions.RunContinuationsAsynchronously);
}
