#nullable enable

namespace Hollywood;

/// <summary>
/// Describes an exception observed by an actor runtime.
/// </summary>
/// <param name="ActorName">The failed actor name.</param>
/// <param name="ActorType">The failed actor type.</param>
/// <param name="MessageType">The failed message type, if message processing selected one.</param>
/// <param name="Exception">The original exception.</param>
public sealed record ActorFailure(
    string ActorName,
    Type ActorType,
    Type? MessageType,
    Exception Exception);
