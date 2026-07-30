#nullable enable

internal sealed class AsyncGate
{
    private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task Entered => _entered.Task;

    public async ValueTask PauseAsync()
    {
        _entered.TrySetResult();
        await _release.Task;
    }

    public ValueTask PauseAsync(string _) => PauseAsync();

    public void Release() => _release.TrySetResult();
}
