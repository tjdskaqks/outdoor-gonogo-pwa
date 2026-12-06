using System.Text.Json;
using OutdoorGoNoGo.App.Data;

namespace OutdoorGoNoGo.App.Push;

public sealed class PushNotificationWorker(
    PushNotificationQueue queue,
    IWebPushClient pushClient,
    SqlitePushSubscriptionStore store,
    ILogger<PushNotificationWorker> logger) : BackgroundService
{
    public async Task ProcessOneAsync(PushAlertJob job, CancellationToken ct = default)
    {
        var payload = JsonSerializer.Serialize(
            new PushPayloadDto(job.Title, job.Body, job.Url),
            AppJsonContext.Default.PushPayloadDto);

        var result = await pushClient.SendAsync(job.Subscription, payload, ct);
        if (result == PushSendResult.Gone)
        {
            await store.DeleteByEndpointAsync(job.Subscription.Endpoint, ct);
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        queue.TryComplete();
        await base.StopAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var job in queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await ProcessOneAsync(job, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Web Push 작업 처리 중 오류 발생(Endpoint: {Endpoint})", job.Subscription.Endpoint);
            }
        }
    }
}
