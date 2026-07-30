#nullable enable

namespace Hollywood;

/// <summary>
/// An actor processes one message at a time.
/// </summary>
public abstract class Actor
{
    private readonly List<(Type MessageType, Func<object, ValueTask> Invoke)> _handlers = [];

    /// <summary>
    /// Initializes a new actor.
    /// </summary>
    protected Actor()
    {
    }

    /// <summary>
    /// Registers a synchronous message handler.
    /// </summary>
    /// <typeparam name="T">The handler accepts this message type.</typeparam>
    /// <param name="handler">The actor invokes this handler for a compatible message.</param>
    protected void Receive<T>(Action<T> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _handlers.Add((typeof(T), message =>
        {
            handler((T)message);
            return ValueTask.CompletedTask;
        }
        ));
    }

    /// <summary>
    /// Registers an asynchronous message handler.
    /// </summary>
    /// <typeparam name="T">The handler accepts this message type.</typeparam>
    /// <param name="handler">The actor awaits this handler for a compatible message.</param>
    protected void ReceiveAsync<T>(Func<T, ValueTask> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _handlers.Add((
            typeof(T),
            message => handler((T)message)));
    }

    internal async ValueTask DispatchAsync(object message)
    {
        var messageType = message.GetType();
        foreach (var handler in _handlers)
        {
            if (handler.MessageType.IsAssignableFrom(messageType))
            {
                await handler.Invoke(message);
                return;
            }
        }
    }
}
