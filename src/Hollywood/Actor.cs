#nullable enable

using System.Diagnostics;

namespace Hollywood;

/// <summary>
/// Defines an actor that processes one message at a time.
/// </summary>
public abstract class Actor
{
    private readonly List<MessageHandler> _handlers = [];
    private IActorRef? _self;
    private bool _configurationComplete;

    /// <summary>
    /// Initializes a new actor.
    /// </summary>
    protected Actor()
    {
    }

    /// <summary>
    /// Gets the reference for this actor.
    /// </summary>
    protected IActorRef Self => _self ?? ActorInvocation.CurrentSelf;

    /// <summary>
    /// Gets the sender of the current message.
    /// </summary>
    protected IActorRef Sender => ActorInvocation.CurrentSender;

    /// <summary>
    /// Runs before the actor processes its first message.
    /// </summary>
    /// <param name="cancellationToken">The startup cancellation token.</param>
    /// <returns>The asynchronous operation.</returns>
    protected virtual ValueTask PreStartAsync(CancellationToken cancellationToken) =>
        ValueTask.CompletedTask;

    /// <summary>
    /// Runs when the actor stops.
    /// </summary>
    /// <returns>The asynchronous operation.</returns>
    protected virtual ValueTask PostStopAsync() => ValueTask.CompletedTask;

    /// <summary>
    /// Registers a synchronous message handler.
    /// </summary>
    /// <typeparam name="T">The accepted message type.</typeparam>
    /// <param name="handler">The message handler.</param>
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
    /// <typeparam name="T">The accepted message type.</typeparam>
    /// <param name="handler">The message handler.</param>
    protected void ReceiveAsync<T>(Func<T, ValueTask> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        Register(typeof(T), message => handler((T)message));
    }

    internal void Initialize(IActorRef self)
    {
        _self = self;
        _configurationComplete = true;
    }

    internal ValueTask StartAsync(CancellationToken cancellationToken) =>
        PreStartAsync(cancellationToken);

    internal ValueTask StopAsync() => PostStopAsync();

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

        Trace.TraceWarning(
            "Actor '{0}' of type '{1}' did not handle message type '{2}'.",
            Self.Name,
            GetType().FullName,
            messageType.FullName);
    }

    private void Register(Type messageType, Func<object, ValueTask> handler)
    {
        if (_configurationComplete)
        {
            throw new InvalidOperationException(
                "Message handlers can only be registered during actor construction.");
        }

        if (_handlers.Any(candidate => candidate.MessageType == messageType))
        {
            throw new InvalidOperationException(
                $"A handler for '{messageType}' is already registered.");
        }

        if (_handlers.Any(candidate => candidate.MessageType == typeof(object)))
        {
            throw new InvalidOperationException(
                "No handler can follow an object handler.");
        }

        _handlers.Add(new MessageHandler(messageType, handler));
    }

    private sealed record MessageHandler(
        Type MessageType,
        Func<object, ValueTask> Invoke);
}

internal sealed class ActorInvocation(
    IActorRef self,
    IActorRef sender)
{
    private static readonly AsyncLocal<ActorInvocation?> Ambient = new();

    private bool _isValid = true;

    internal static IActorRef CurrentSelf =>
        Ambient.Value is { _isValid: true } invocation
            ? invocation.Self
            : ActorRefs.Nobody;

    internal static IActorRef CurrentSender =>
        Ambient.Value is { _isValid: true } invocation
            ? invocation.Sender
            : ActorRefs.Nobody;

    internal static IActorRef ImplicitSender => CurrentSelf;

    private IActorRef Self { get; } = self;
    private IActorRef Sender { get; } = sender;

    internal static Scope Enter(IActorRef self, IActorRef sender)
    {
        var previous = Ambient.Value;
        var current = new ActorInvocation(self, sender);
        Ambient.Value = current;
        return new Scope(current, previous);
    }

    internal readonly struct Scope(
        ActorInvocation current,
        ActorInvocation? previous) : IDisposable
    {
        public void Dispose()
        {
            current._isValid = false;
            Ambient.Value = previous;
        }
    }
}
