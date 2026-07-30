#nullable enable

using System.Diagnostics;

namespace MonitoringActorCellSubstitutionPrototype;

internal sealed record Carrier(
    ActivityContext Context,
    KeyValuePair<string, string?>[] Baggage);
