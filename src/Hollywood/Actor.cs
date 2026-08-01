#nullable enable

using System.Diagnostics;

namespace Hollywood;

/// <summary>
/// An actor processes one message at a time.
/// </summary>
public abstract class Actor
{
    private readonly ActorInvocation? _constructionInvocation = ActorInvocation.Current;
    private List<MessageHandler> _handlers = [];
    private List<MessageHandler>? _configurationHandlers;
    private IActorRef? _self;
    private bool _configurationComplete;

    /// <summary>
    /// Initializes a new actor.
    /// </summary>
    protected Actor()
    {
    }

    /// <summary>
    /// Gets this actor's stable reference.
    /// </summary>
    protected IActorRef Self => _self ?? ActorInvocation.CurrentSelf ?? throw new InvalidOperationException("The actor is not active in an actor system.");

    /// <summary>
    /// Gets the sender of the current message.
    /// </summary>
    protected IActorRef Sender => ActorInvocation.CurrentSender(this);

    /// <summary>
    /// Requests that this actor stops after the current message.
    /// </summary>
    protected void Stop() => ActorInvocation.RequestStop(this);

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
        _configurationComplete = true;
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
        Register(typeof(T), message =>
        {
            handler((T)message);
            return ValueTask.CompletedTask;
        });
    }

    /// <summary>
    /// Registers an asynchronous message handler.
    /// </summary>
    /// <typeparam name="T">The handler accepts this message type.</typeparam>
    /// <param name="handler">The actor awaits this handler for a compatible message.</param>
    protected void Receive<T>(Func<T, ValueTask> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        Register(typeof(T), message => handler((T)message));
    }

    /// <summary>
    /// Registers an asynchronous message handler.
    /// </summary>
    /// <typeparam name="T">The handler accepts this message type.</typeparam>
    /// <param name="handler">The actor awaits this handler for a compatible message.</param>
    protected void ReceiveAsync<T>(Func<T, ValueTask> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        Register(typeof(T), message => handler((T)message));
    }

    /// <summary>
    /// Replaces the complete active message handler set.
    /// </summary>
    /// <param name="configure">The action registers the replacement handlers.</param>
    protected void Become(Action configure)
    {
        ArgumentNullException.ThrowIfNull(configure);

        if (_configurationComplete)
        {
            if (!ActorInvocation.CanBecome(this))
            {
                return;
            }
        }
        else if (_constructionInvocation is { IsValid: false })
        {
            throw new InvalidOperationException(
                "Become can only run during active actor work.");
        }

        var replacement = new List<MessageHandler>();
        var previous = _configurationHandlers;
        _configurationHandlers = replacement;
        try
        {
            configure();
            _handlers = replacement;
        }
        finally
        {
            _configurationHandlers = previous;
        }
    }

    /// <summary>
    /// Reports a message as unhandled.
    /// </summary>
    /// <param name="message">The message that the actor did not handle.</param>
    protected void Unhandled(object message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var invocation = ActorInvocation.RequireMessage(this);
        if (!invocation.TryMarkUnhandled())
        {
            return;
        }

        var actorType = GetType().FullName ?? GetType().Name;
        var messageType = message.GetType().FullName ?? message.GetType().Name;
        Trace.TraceWarning(
            "Actor '{0}' of type '{1}' did not handle message type '{2}'.",
            Self.Name,
            actorType,
            messageType);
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

        Unhandled(message);
    }

    private void Register(Type messageType, Func<object, ValueTask> handler)
    {
        if (_configurationComplete && _configurationHandlers is null)
        {
            throw new InvalidOperationException(
                "Message handlers can only be registered during actor construction or behaviour configuration.");
        }

        var handlers = _configurationHandlers ?? _handlers;
        if (handlers.Any(candidate => candidate.MessageType == messageType))
        {
            throw new InvalidOperationException(
                $"A handler for '{messageType}' is already registered.");
        }

        if (handlers.Any(candidate => candidate.MessageType == typeof(object)))
        {
            throw new InvalidOperationException(
                "No handler can follow an object handler.");
        }

        handlers.Add(new MessageHandler(messageType, handler));
    }

    private sealed record MessageHandler(
        Type MessageType,
        Func<object, ValueTask> Invoke);
}
