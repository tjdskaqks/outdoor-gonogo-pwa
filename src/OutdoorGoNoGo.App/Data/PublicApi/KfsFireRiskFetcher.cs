using System.Globalization;
using System.Text.Json;
using OutdoorGoNoGo.App.Domain;

namespace OutdoorGoNoGo.App.Data.PublicApi;

/// <summary>
/// 산림청 산불위험예보(forestPointV2) 페처 — 3시간 단위 캐시로 일 1,000건 한도 보호.
/// </summary>
public sealed class KfsFireRiskFetcher(HttpClient httpClient, string serviceKey, TimeProvider timeProvider)
{
    private static readonly TimeSpan CacheWindow = TimeSpan.FromHours(3);
    private static readonly TimeSpan FailureCooldown = TimeSpan.FromMinutes(10);
    private readonly string _encodedKey = PublicApiKeyNormalizer.NormalizeForQuery(serviceKey);
    private readonly Lock _cacheLock = new();
    private DateTimeOffset _cachedAt = DateTimeOffset.MinValue;
    private IReadOnlyDictionary<string, int?>? _cachedData;
    private DateTimeOffset _lastFailedAt = DateTimeOffset.MinValue;
    private AgencyFetchResult<IReadOnlyDictionary<string, int?>>.Failed? _lastFailure;

    public async Task<AgencyFetchResult<IReadOnlyDictionary<string, int?>>> FetchAsync(
        IReadOnlyList<Spot> spots,
        CancellationToken ct = default)
    {
        var now = timeProvider.GetUtcNow();
        using (_cacheLock.EnterScope())
        {
            if (_cachedData is not null && now - _cachedAt < CacheWindow)
            {
                return new AgencyFetchResult<IReadOnlyDictionary<string, int?>>.Ok(_cachedData);
            }

            if (_lastFailure is not null && now - _lastFailedAt < FailureCooldown)
            {
                return _lastFailure;
            }
        }

        try
        {
            var url = $"https://apis.data.go.kr/1400377/forestPointV2/forestPointListSidoSearch" +
                      $"?serviceKey={_encodedKey}&numOfRows=20&pageNo=1&_type=json&excludeForecast=0";

            using var response = await httpClient.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode)
            {
                var code = (int)response.StatusCode;
                var failed = new AgencyFetchResult<IReadOnlyDictionary<string, int?>>.Failed("KFS", $"HTTP {code}", code);
                using (_cacheLock.EnterScope())
                {
                    _lastFailedAt = now;
                    _lastFailure = failed;
                }

                return failed;
            }

            var json = await response.Content.ReadAsStringAsync(ct);
            var nationalMean = ParseMeanFireRisk(json);

            Dictionary<string, int?> bySpot = new(spots.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var spot in spots)
            {
                bySpot[spot.Id] = nationalMean;
            }

            using (_cacheLock.EnterScope())
            {
                _cachedData = bySpot;
                _cachedAt = now;
            }

            return new AgencyFetchResult<IReadOnlyDictionary<string, int?>>.Ok(bySpot);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new AgencyFetchResult<IReadOnlyDictionary<string, int?>>.Failed("KFS", ex.Message);
        }
    }

    private static int? ParseMeanFireRisk(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("response", out var resp)
            || !resp.TryGetProperty("body", out var body)
            || !body.TryGetProperty("items", out var items)
            || !items.TryGetProperty("item", out var itemElem))
        {
            return null;
        }

        var first = itemElem.ValueKind == JsonValueKind.Array && itemElem.GetArrayLength() > 0
            ? itemElem[0]
            : itemElem;

        if (first.ValueKind != JsonValueKind.Object || !first.TryGetProperty("meanavg", out var meanProp))
        {
            return null;
        }

        var raw = meanProp.ValueKind == JsonValueKind.String ? meanProp.GetString() : meanProp.ToString();
        return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var val)
            ? (int)Math.Clamp(Math.Round(val), 0, 100)
            : null;
    }
}
