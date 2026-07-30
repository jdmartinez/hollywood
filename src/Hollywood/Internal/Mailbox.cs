#nullable enable

using System.Threading.Channels;

namespace Hollywood;

internal class Envelope(
    object message,
    IActorRef sender)
{
    internal object Message { get; } = message;
    internal IActorRef Sender { get; } = sender;
}

internal sealed class Mailbox
{
    private readonly Channel<Envelope> _channel = Channel.CreateUnbounded<Envelope>(
        new UnboundedChannelOptions
        {
            AllowSynchronousContinuations = false,
            SingleReader = true,
            SingleWriter = false
        });

    internal void Complete() => _channel.Writer.TryComplete();

    internal void Discard()
    {
        while (_channel.Reader.TryRead(out _))
        {
        }
    }

    internal bool Enqueue(Envelope envelope) => _channel.Writer.TryWrite(envelope);

    internal bool TryTake(out Envelope? envelope) =>
        _channel.Reader.TryRead(out envelope);

    internal ValueTask<bool> WaitToReadAsync() =>
        _channel.Reader.WaitToReadAsync();
}
