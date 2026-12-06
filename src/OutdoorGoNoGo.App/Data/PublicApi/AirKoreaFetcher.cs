using System.Globalization;
using System.Text.Json;
using OutdoorGoNoGo.App.Domain;

namespace OutdoorGoNoGo.App.Data.PublicApi;

/// <summary>
/// 에어코리아 시도별 일괄 조회 페처 (17개 시도 x 24h = 408건/일, 일 500건 개발 한도 준수).
/// 50분 배치 캐시로 48시간 슬롯 루프 중 중복 호출을 방지합니다.
/// </summary>
public sealed class AirKoreaFetcher(HttpClient httpClient, string serviceKey, TimeProvider? timeProvider = null)
{
    private static readonly TimeSpan CacheWindow = TimeSpan.FromMinutes(50);
    private static readonly TimeSpan FailureCooldown = TimeSpan.FromMinutes(10);
    private readonly string _encodedKey = PublicApiKeyNormalizer.NormalizeForQuery(serviceKey);
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    private readonly Lock _cacheLock = new();
    private DateTimeOffset _cachedAt = DateTimeOffset.MinValue;
    private IReadOnlyDictionary<string, double?>? _cachedBySpot;
    private DateTimeOffset _lastFailedAt = DateTimeOffset.MinValue;
    private AgencyFetchResult<IReadOnlyDictionary<string, double?>>.Failed? _lastFailure;

    public static double? ParsePm25(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim();
        if (trimmed == "-" || trimmed.Contains("장애", StringComparison.Ordinal) || trimmed.Contains("점검", StringComparison.Ordinal))
        {
            return null;
        }

        return double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value >= 0
            ? value
            : null;
    }

    public async Task<AgencyFetchResult<IReadOnlyDictionary<string, double?>>> FetchAsync(
        IReadOnlyList<Spot> spots,
        CancellationToken ct = default)
    {
        var now = _timeProvider.GetUtcNow();
        using (_cacheLock.EnterScope())
        {
            if (_cachedBySpot is not null && now - _cachedAt < CacheWindow)
            {
                return new AgencyFetchResult<IReadOnlyDictionary<string, double?>>.Ok(_cachedBySpot);
            }

            if (_lastFailure is not null && now - _lastFailedAt < FailureCooldown)
            {
                return _lastFailure;
            }
        }

        Dictionary<string, double?> byStation = new(StringComparer.OrdinalIgnoreCase);

        try
        {
            foreach (var sidoGroup in spots.GroupBy(static s => s.SidoName, StringComparer.Ordinal))
            {
                ct.ThrowIfCancellationRequested();
                var sido = sidoGroup.Key;
                var url = $"https://apis.data.go.kr/B552584/ArpltnInforInqireSvc/getCtprvnRltmMesureDnsty" +
                          $"?serviceKey={_encodedKey}&returnType=json&numOfRows=100&pageNo=1" +
                          $"&sidoName={Uri.EscapeDataString(sido)}&ver=1.3";

                using var response = await httpClient.GetAsync(url, ct);
                if (!response.IsSuccessStatusCode)
                {
                    var code = (int)response.StatusCode;
                    var failed = new AgencyFetchResult<IReadOnlyDictionary<string, double?>>.Failed("AirKorea", $"HTTP {code}", code);
                    using (_cacheLock.EnterScope())
                    {
                        _lastFailedAt = now;
                        _lastFailure = failed;
                    }

                    return failed;
                }

                var json = await response.Content.ReadAsStringAsync(ct);
                ParseSidoStations(json, byStation);
            }

            Dictionary<string, double?> bySpot = new(spots.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var spot in spots)
            {
                bySpot[spot.Id] = byStation.GetValueOrDefault(spot.AirStation);
            }

            using (_cacheLock.EnterScope())
            {
                _cachedBySpot = bySpot;
                _cachedAt = now;
            }

            return new AgencyFetchResult<IReadOnlyDictionary<string, double?>>.Ok(bySpot);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new AgencyFetchResult<IReadOnlyDictionary<string, double?>>.Failed("AirKorea", ex.Message);
        }
    }

    private static void ParseSidoStations(string json, Dictionary<string, double?> byStation)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("response", out var resp)
            || !resp.TryGetProperty("body", out var body)
            || !body.TryGetProperty("items", out var items)
            || items.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var item in items.EnumerateArray())
        {
            var stationName = item.TryGetProperty("stationName", out var st) ? st.GetString() : null;
            if (string.IsNullOrWhiteSpace(stationName))
            {
                continue;
            }

            var pm25Raw = item.TryGetProperty("pm25Value", out var pm) ? pm.GetString() : null;
            byStation[stationName] = ParsePm25(pm25Raw);
        }
    }
}
