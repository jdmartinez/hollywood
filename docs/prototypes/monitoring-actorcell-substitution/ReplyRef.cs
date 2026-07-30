#nullable enable

using System.Diagnostics;

namespace MonitoringActorCellSubstitutionPrototype;

internal sealed class ReplyRef<T> : IActorRefMachine
{
    private readonly TaskCompletionSource<T> _completion = new(
        TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenRegistration _registration;
    private int _settled;

    public ReplyRef(CancellationToken cancellationToken)
    {
        if (cancellationToken.CanBeCanceled)
            _registration = cancellationToken.Register(() => SetCancelled(cancellationToken));
    }

    public string Name => "$ask";
    public Task<T> Task => _completion.Task;
    public void Tell(object message) => Set(message);
    public void Tell(object message, IActorRefMachine sender) => Set(message);
    public Task<TResponse> Ask<TResponse>(object message, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    private void Set(object message)
    {
        if (Interlocked.Exchange(ref _settled, 1) != 0)
            return;

        if (message is T value)
            _completion.TrySetResult(value);
        else
            _completion.TrySetException(new InvalidCastException());
        _registration.Dispose();
    }

    private void SetCancelled(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _settled, 1) != 0)
            return;
        _completion.TrySetCanceled(cancellationToken);
    }
}
