using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;
using OutdoorGoNoGo.App.Domain;

namespace OutdoorGoNoGo.App.Data.PublicApi;

/// <summary>
/// 국립해양조사원(바다누리) 해안 거점 전용 파고 페처 (선택 키).
/// KhoaServiceKey 미설정 시 HTTP 호출 없이 빈 성공 결과를 반환해 기상청 해안 WAV 파고를 자연스럽게 사용합니다.
/// </summary>
public sealed class KhoaOceanFetcher(HttpClient httpClient, string serviceKey, TimeProvider? timeProvider = null)
{
    private static readonly TimeSpan CacheWindow = TimeSpan.FromMinutes(50);
    private static readonly IReadOnlyDictionary<string, double?> EmptyResult = FrozenDictionary<string, double?>.Empty;

    private readonly string _encodedKey = PublicApiKeyNormalizer.NormalizeForQuery(serviceKey);
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    private readonly Lock _cacheLock = new();
    private DateTimeOffset _cachedAt = DateTimeOffset.MinValue;
    private IReadOnlyDictionary<string, double?>? _cachedBySpot;

    public async Task<AgencyFetchResult<IReadOnlyDictionary<string, double?>>> FetchAsync(
        IReadOnlyList<Spot> spots,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(serviceKey))
        {
            return new AgencyFetchResult<IReadOnlyDictionary<string, double?>>.Ok(EmptyResult);
        }

        var now = _timeProvider.GetUtcNow();
        using (_cacheLock.EnterScope())
        {
            if (_cachedBySpot is not null && now - _cachedAt < CacheWindow)
            {
                return new AgencyFetchResult<IReadOnlyDictionary<string, double?>>.Ok(_cachedBySpot);
            }
        }

        Dictionary<string, double?> byStation = new(StringComparer.OrdinalIgnoreCase);

        try
        {
            var coastalStations = spots
                .Where(static s => s.Terrain == Terrain.Coastal && !string.IsNullOrWhiteSpace(s.OceanStation))
                .Select(static s => s.OceanStation!)
                .Distinct(StringComparer.OrdinalIgnoreCase);

            foreach (var station in coastalStations)
            {
                ct.ThrowIfCancellationRequested();
                var url = $"https://www.khoa.go.kr/api/oceangrid/buObsRecent/search.do" +
                          $"?ServiceKey={_encodedKey}&ObsCode={Uri.EscapeDataString(station)}&ResultType=json";

                using var response = await httpClient.GetAsync(url, ct);
                if (!response.IsSuccessStatusCode)
                {
                    var code = (int)response.StatusCode;
                    return new AgencyFetchResult<IReadOnlyDictionary<string, double?>>.Failed("KHOA", $"HTTP {code}", code);
                }

                var json = await response.Content.ReadAsStringAsync(ct);
                byStation[station] = ParseWaveHeight(json);
            }

            Dictionary<string, double?> bySpot = new(StringComparer.OrdinalIgnoreCase);
            foreach (var spot in spots)
            {
                if (spot.Terrain == Terrain.Coastal && spot.OceanStation is { } st && byStation.TryGetValue(st, out var wave))
                {
                    bySpot[spot.Id] = wave;
                }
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
            return new AgencyFetchResult<IReadOnlyDictionary<string, double?>>.Failed("KHOA", ex.Message);
        }
    }

    private static double? ParseWaveHeight(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("result", out var result)
            || !result.TryGetProperty("data", out var data))
        {
            return null;
        }

        var item = data.ValueKind == JsonValueKind.Array && data.GetArrayLength() > 0
            ? data[0]
            : data;

        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("wave_height", out var wh))
        {
            return null;
        }

        var raw = wh.ValueKind == JsonValueKind.String ? wh.GetString() : wh.ToString();
        return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var val) && val is >= 0 and < 30
            ? val
            : null;
    }
}
