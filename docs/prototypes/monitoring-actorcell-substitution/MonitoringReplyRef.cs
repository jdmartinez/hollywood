#nullable enable

using System.Diagnostics;

namespace MonitoringActorCellSubstitutionPrototype;

internal sealed class MonitoringReplyRef<T> : IActorRefMachine
{
    private readonly TaskCompletionSource<T> _completion = new(
        TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Activity? _activity;
    private readonly Probe _probe;
    private readonly CancellationTokenRegistration _registration;
    private int _settled;

    public MonitoringReplyRef(
        CancellationToken cancellationToken,
        Activity? activity,
        Probe probe)
    {
        _activity = activity;
        _probe = probe;
        if (cancellationToken.CanBeCanceled)
            _registration = cancellationToken.Register(
                () => Cancel(cancellationToken));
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

        var result = message is T ? "response" : "wrong-type";
        if (message is T value)
            _completion.TrySetResult(value);
        else
            _completion.TrySetException(new InvalidCastException());
        End(result);
        _registration.Dispose();
    }

    private void Cancel(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _settled, 1) != 0)
            return;
        _completion.TrySetCanceled(cancellationToken);
        End("cancelled");
    }

    private void End(string result)
    {
        _activity?.Stop();
        _probe.Add($"ask end:{result}");
    }
}
