#nullable enable

namespace Hollywood;

/// <summary>
/// Configures an actor system before creation.
/// </summary>
public sealed class HollywoodConfigurationBuilder
{
    internal HollywoodConfigurationBuilder()
    {
    }

    internal ActorCellFactory ActorCellFactory { get; private set; } =
        static (name, factory, stopped) => new ActorCell(name, factory, stopped);

    internal void SetActorCellFactory(ActorCellFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ActorCellFactory = factory;
    }
}

internal delegate ActorCell ActorCellFactory(
    string name,
    Func<Actor> actorFactory,
    Action<ActorCell> stopped);
