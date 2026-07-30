#nullable enable

namespace Hollywood;

internal sealed class Envelope(object message)
{
    internal object Message { get; } = message;
}
