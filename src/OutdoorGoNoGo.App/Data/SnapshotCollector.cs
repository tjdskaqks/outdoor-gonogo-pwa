using System.Net;
using OutdoorGoNoGo.App.Domain;
using OutdoorGoNoGo.App.Push;

namespace OutdoorGoNoGo.App.Data;

public sealed class SnapshotCollector(
    IConditionSource source,
    SqliteSnapshotStore store,
    TimeProvider timeProvider,
    ILogger<SnapshotCollector> logger,
    VerdictTransitionDetector? transitionDetector = null) : BackgroundService
{
    private const int ForecastHorizonHours = 48;

    public static DateTimeOffset GetNextRunUtc(DateTimeOffset nowUtc)
    {
        var utc = nowUtc.UtcDateTime;
        var candidate = new DateTimeOffset(utc.Year, utc.Month, utc.Day, utc.Hour, 15, 0, TimeSpan.Zero);
        return nowUtc >= candidate ? candidate.AddHours(1) : candidate;
    }

    public async Task RunOnceAsync(CancellationToken ct = default)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var baseHour = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, 0, 0, TimeSpan.Zero);

        List<ConditionSnapshot> batch = [];
        try
        {
            for (var offset = 0; offset <= ForecastHorizonHours; offset++)
            {
                ct.ThrowIfCancellationRequested();
                var targetHour = baseHour.AddHours(offset);
                var fetched = await source.FetchAsync(targetHour, ct);
                batch.AddRange(fetched);
            }

            if (batch.Count > 0)
            {
                await store.UpsertAsync(batch, ct);
                if (transitionDetector is not null)
                {
                    await transitionDetector.DetectAndEnqueueAsync(ct);
                }
            }
        }
        catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.TooManyRequests or >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError)
        {
            logger.LogWarning(ex, "공공 API 쿼터/클라이언트 오류({StatusCode})로 수집을 즉시 중단하고 직전 스냅샷을 유지합니다.", ex.StatusCode);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "스냅샷 배치 수집 중 오류가 발생해 직전 스냅샷을 유지합니다.");
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await store.EnsureInitializedAsync(stoppingToken);

        if (!await store.HasAnyAsync(stoppingToken))
        {
            await RunOnceAsync(stoppingToken);
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            var now = timeProvider.GetUtcNow();
            var nextRun = GetNextRunUtc(now);
            var delay = nextRun - now;
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, timeProvider, stoppingToken);
            }

            await RunOnceAsync(stoppingToken);
        }
    }
}
