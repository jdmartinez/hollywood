#nullable enable

using System.Diagnostics;

namespace MonitoringActorCellSubstitutionPrototype;

internal sealed record MonitoringOptions(
    bool Propagation = true,
    bool Tracing = true,
    bool LifecycleTracing = false,
    bool MailboxMeasurement = false,
    bool Logging = true,
    bool RootReceives = false,
    Func<string, Type, bool>? TraceFilter = null);
