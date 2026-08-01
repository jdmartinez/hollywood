#nullable enable

namespace Hollywood;

/// <summary>
/// An actor processes one message at a time.
/// </summary>
public abstract class Actor
{
    private readonly List<(Type MessageType, Func<object, ValueTask> Invoke)> _handlers = [];
    private IActorRef? _self;

    /// <summary>
    /// Initializes a new actor.
    /// </summary>
    protected Actor()
    {
    }

    /// <summary>
    /// Gets this actor's stable reference.
    /// </summary>
    protected IActorRef Self => _self ?? ActorCell.CurrentSelf ?? throw new InvalidOperationException("The actor is not active in an actor system.");

    /// <summary>
    /// Runs before the actor can process messages.
    /// </summary>
    /// <param name="cancellationToken">The token cancels startup work.</param>
    protected virtual ValueTask PreStartAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    /// <summary>
    /// Runs when the actor instance stops.
    /// </summary>
    protected virtual ValueTask PostStopAsync() => ValueTask.CompletedTask;

    internal void SetSelf(IActorRef self)
    {
        ArgumentNullException.ThrowIfNull(self);
        _self = self;
    }

    internal ValueTask RunPreStartAsync(CancellationToken cancellationToken) =>
        PreStartAsync(cancellationToken);

    internal ValueTask RunPostStopAsync() => PostStopAsync();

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
    protected void Receive<T>(Func<T, ValueTask> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _handlers.Add((typeof(T), message => handler((T)message)));
    }

    internal async ValueTask DispatchAsync(object message)
    {
        var messageType = message.GetType();
        foreach (var (MessageType, Invoke) in _handlers)
        {
            if (MessageType.IsAssignableFrom(messageType))
            {
                await Invoke(message);
                return;
            }
        }
    }
}
