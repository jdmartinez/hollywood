#nullable enable

namespace Hollywood;

internal sealed class ActorInvocationToken
{
    private int _isValid = 1;

    internal bool IsValid => Volatile.Read(ref _isValid) != 0;

    internal void Invalidate() => Volatile.Write(ref _isValid, 0);
}
