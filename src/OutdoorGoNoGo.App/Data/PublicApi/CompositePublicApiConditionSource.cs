using OutdoorGoNoGo.App.Domain;

namespace OutdoorGoNoGo.App.Data.PublicApi;

/// <summary>
/// 4개 기관(기상청·에어코리아·국립해양조사원·산림청)을 독립 격리 수집하고,
/// 일부 기관 장애 시 직전 SQLite 스냅샷으로 필드 단위 폴백 + IsEstimated(추정) 표기.
/// 일몰은 로컬 SunCalc 수식으로 계산(외부 호출 0건).
/// </summary>
public sealed class CompositePublicApiConditionSource(
    KmaForecastFetcher kma,
    AirKoreaFetcher airKorea,
    KhoaOceanFetcher khoa,
    KfsFireRiskFetcher kfs,
    SqliteSnapshotStore store,
    TimeProvider timeProvider,
    ILogger<CompositePublicApiConditionSource> logger) : IConditionSource
{
    private static readonly TimeSpan KstOffset = TimeSpan.FromHours(9);

    public async Task<IReadOnlyList<ConditionSnapshot>> FetchAsync(DateTimeOffset hour, CancellationToken ct = default)
    {
        var spots = SpotCatalog.All;
        var utc = hour.UtcDateTime;
        var normalizedTarget = new DateTimeOffset(utc.Year, utc.Month, utc.Day, utc.Hour, 0, 0, TimeSpan.Zero);
        var targetKst = normalizedTarget.ToOffset(KstOffset);
        var fetchedAt = timeProvider.GetUtcNow();

        var kmaTask = kma.FetchAsync(spots, normalizedTarget, ct);
        var airTask = airKorea.FetchAsync(spots, ct);
        var khoaTask = khoa.FetchAsync(spots, ct);
        var kfsTask = kfs.FetchAsync(spots, ct);

        await Task.WhenAll(kmaTask, airTask, khoaTask, kfsTask);

        var kmaResult = await kmaTask;
        var airResult = await airTask;
        var khoaResult = await khoaTask;
        var kfsResult = await kfsTask;

        LogIfFailed(kmaResult);
        LogIfFailed(airResult);
        LogIfFailed(khoaResult);
        LogIfFailed(kfsResult);

        var kmaMap = kmaResult is AgencyFetchResult<IReadOnlyDictionary<string, KmaSpotObservation>>.Ok kmaOk ? kmaOk.Data : null;
        var airMap = airResult is AgencyFetchResult<IReadOnlyDictionary<string, double?>>.Ok airOk ? airOk.Data : null;
        var khoaMap = khoaResult is AgencyFetchResult<IReadOnlyDictionary<string, double?>>.Ok khoaOk ? khoaOk.Data : null;
        var kfsMap = kfsResult is AgencyFetchResult<IReadOnlyDictionary<string, int?>>.Ok kfsOk ? kfsOk.Data : null;

        var anyAgencyFailed = kmaMap is null || airMap is null || khoaMap is null || kfsMap is null;

        var results = new ConditionSnapshot[spots.Count];
        for (var i = 0; i < spots.Count; i++)
        {
            var spot = spots[i];
            ConditionSnapshot? previous = anyAgencyFailed
                ? await store.GetAsync(spot.Id, normalizedTarget, ct)
                : null;

            var kmaObs = kmaMap is not null && kmaMap.TryGetValue(spot.Id, out var ko) ? ko : null;

            var windMs = kmaObs?.WindMs ?? previous?.WindMs;
            var precipMmH = kmaObs?.PrecipMmH ?? previous?.PrecipMmH;
            var tempC = kmaObs?.TempC ?? previous?.TempC;
            var weatherWarning = kmaObs?.WeatherWarning ?? previous?.WeatherWarning ?? false;

            double? pm25 = airMap is not null && airMap.TryGetValue(spot.Id, out var airVal)
                ? airVal
                : previous?.Pm25;

            double? waveM = null;
            if (spot.Terrain == Terrain.Coastal)
            {
                var khoaWave = khoaMap is not null && khoaMap.TryGetValue(spot.Id, out var kw) ? kw : null;
                waveM = khoaWave ?? kmaObs?.CoastalWaveM ?? previous?.WaveM;
            }

            int? fireRisk = kfsMap is not null && kfsMap.TryGetValue(spot.Id, out var fr)
                ? fr
                : previous?.FireRiskIndex;

            var (_, sunset) = SunCalc.GetSunTimesKst(spot.Lat, spot.Lon, DateOnly.FromDateTime(targetKst.Date));

            var usedFallback = anyAgencyFailed && (
                (kmaMap is null && previous is not null)
                || (airMap is null && previous?.Pm25 is not null)
                || (khoaMap is null && spot.Terrain == Terrain.Coastal && previous?.WaveM is not null)
                || (kfsMap is null && previous?.FireRiskIndex is not null));

            results[i] = new ConditionSnapshot(
                spot.Id,
                normalizedTarget,
                fetchedAt,
                windMs,
                waveM,
                precipMmH,
                pm25,
                fireRisk,
                tempC,
                weatherWarning,
                sunset,
                IsEstimated: usedFallback || anyAgencyFailed);
        }

        return results;
    }

    private void LogIfFailed<T>(AgencyFetchResult<T> result)
    {
        if (result is AgencyFetchResult<T>.Failed failed)
        {
            logger.LogWarning("공공 API 기관({Agency}) 수집 실패({Reason}) — 타 기관 데이터는 정상 적재하고 직전 스냅샷으로 폴백합니다.", failed.Agency, failed.Reason);
        }
    }
}
