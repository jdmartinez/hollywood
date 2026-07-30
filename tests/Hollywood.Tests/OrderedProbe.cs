#nullable enable

using System.Collections.Concurrent;

namespace Hollywood.Tests;

internal sealed class OrderedProbe
{
    private readonly ConcurrentQueue<int> _values = new();
    private int _activeHandlers;
    private int _handledMessages;
    private int _handlersOverlapped;

    public TaskCompletionSource Completed { get; } = new(
        TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource FirstRelease { get; } = new(
        TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource FirstStarted { get; } = new(
        TaskCreationOptions.RunContinuationsAsynchronously);
    public bool HandlersOverlapped => Volatile.Read(ref _handlersOverlapped) != 0;
    public int[] Values => _values.ToArray();

    public async ValueTask ProcessAsync(int value)
    {
        if (Interlocked.Increment(ref _activeHandlers) > 1)
        {
            Interlocked.Exchange(ref _handlersOverlapped, 1);
        }

        try
        {
            _values.Enqueue(value);
            if (value == 1)
            {
                FirstStarted.TrySetResult();
                await FirstRelease.Task;
            }
        }
        finally
        {
            Interlocked.Decrement(ref _activeHandlers);
            if (Interlocked.Increment(ref _handledMessages) == 3)
            {
                Completed.TrySetResult();
            }
        }
    }
}
