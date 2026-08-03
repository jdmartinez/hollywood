#nullable enable

namespace Hollywood;

/// <summary>
/// Configures one actor system before it starts.
/// </summary>
public sealed class HollywoodConfigurationBuilder
{
    private Action<ActorFailure>? _failureHandler;

    internal HollywoodConfigurationBuilder()
    {
    }

    /// <summary>
    /// Replaces the callback for failures observed after actor readiness.
    /// </summary>
    /// <param name="handler">The callback receives each observed failure.</param>
    /// <returns>This builder.</returns>
    public HollywoodConfigurationBuilder WithFailureHandler(
        Action<ActorFailure> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _failureHandler = handler;
        return this;
    }

    internal Action<ActorFailure>? FailureHandler => _failureHandler;
}
