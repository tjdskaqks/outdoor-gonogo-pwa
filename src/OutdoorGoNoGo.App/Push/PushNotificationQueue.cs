using System.Threading.Channels;

namespace OutdoorGoNoGo.App.Push;

public sealed class PushNotificationQueue
{
    private readonly Channel<PushAlertJob> _channel = Channel.CreateBounded<PushAlertJob>(
        new BoundedChannelOptions(256)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });

    public ValueTask EnqueueAsync(PushAlertJob job, CancellationToken ct = default) =>
        _channel.Writer.WriteAsync(job, ct);

    public ChannelReader<PushAlertJob> Reader => _channel.Reader;

    public bool TryComplete() => _channel.Writer.TryComplete();
}
