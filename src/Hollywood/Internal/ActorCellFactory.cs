#nullable enable

namespace Hollywood;

internal delegate ActorCell ActorCellFactory(
    string name,
    Func<Actor> actorFactory,
    Action<ActorCell> stopped);
