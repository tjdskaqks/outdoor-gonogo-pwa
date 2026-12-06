using System.Globalization;
using System.Text.Json;
using OutdoorGoNoGo.App.Domain;

namespace OutdoorGoNoGo.App.Data.PublicApi;

/// <summary>
/// 산림청 국립산림과학원 산불위험예보정보 V2 (15084817) 페처.
/// 주의: 쿼리 파라미터는 반드시 대문자 'ServiceKey'를 사용해야 하며(소문자 시 400 NO_OPENAPI_SERVICE_ERROR),
/// 3시간 단위 인메모리 캐시(일 8회)로 일 1,000건 한도를 보호합니다.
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
            // excludeForecast=1: 최신 분석 시점의 17개 시도 산불위험지수를 1회 호출로 수집
            var url = $"https://apis.data.go.kr/1400377/forestPointV2/forestPointListSidoSearchV2" +
                      $"?ServiceKey={_encodedKey}&numOfRows=50&pageNo=1&_type=json&excludeForecast=1";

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
            var (bySido, fallbackMean) = ParseSidoFireRisks(json);

            Dictionary<string, int?> bySpot = new(spots.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var spot in spots)
            {
                bySpot[spot.Id] = bySido.TryGetValue(spot.SidoName, out var sidoRisk)
                    ? sidoRisk
                    : fallbackMean;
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

    private static (Dictionary<string, int> BySido, int? FallbackMean) ParseSidoFireRisks(string json)
    {
        Dictionary<string, int> bySido = new(StringComparer.Ordinal);
        var sum = 0;
        var count = 0;

        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("response", out var resp)
            || !resp.TryGetProperty("body", out var body)
            || !body.TryGetProperty("items", out var items)
            || !items.TryGetProperty("item", out var itemElem))
        {
            return (bySido, null);
        }

        if (itemElem.ValueKind == JsonValueKind.Array)
        {
            foreach (var elem in itemElem.EnumerateArray())
            {
                AccumulateItem(elem, bySido, ref sum, ref count);
            }
        }
        else if (itemElem.ValueKind == JsonValueKind.Object)
        {
            AccumulateItem(itemElem, bySido, ref sum, ref count);
        }

        int? fallback = count > 0 ? (int)Math.Round(sum / (double)count) : null;
        return (bySido, fallback);
    }

    private static void AccumulateItem(JsonElement elem, Dictionary<string, int> bySido, ref int sum, ref int count)
    {
        if (elem.ValueKind != JsonValueKind.Object || !elem.TryGetProperty("meanavg", out var meanProp))
        {
            return;
        }

        var raw = meanProp.ValueKind == JsonValueKind.String ? meanProp.GetString() : meanProp.ToString();
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var val))
        {
            return;
        }

        var risk = (int)Math.Clamp(Math.Round(val), 0, 100);
        sum += risk;
        count++;

        if (elem.TryGetProperty("doname", out var doProp) && doProp.GetString() is { } doName)
        {
            var shortSido = NormalizeSidoName(doName);
            if (!string.IsNullOrEmpty(shortSido))
            {
                bySido.TryAdd(shortSido, risk);
            }
        }
    }

    private static string NormalizeSidoName(string doName)
    {
        var trimmed = doName.Trim();
        return trimmed switch
        {
            _ when trimmed.StartsWith("충청북", StringComparison.Ordinal) => "충북",
            _ when trimmed.StartsWith("충청남", StringComparison.Ordinal) => "충남",
            _ when trimmed.StartsWith("전라북", StringComparison.Ordinal) || trimmed.StartsWith("전북", StringComparison.Ordinal) => "전북",
            _ when trimmed.StartsWith("전라남", StringComparison.Ordinal) => "전남",
            _ when trimmed.StartsWith("경상북", StringComparison.Ordinal) => "경북",
            _ when trimmed.StartsWith("경상남", StringComparison.Ordinal) => "경남",
            _ when trimmed.Length >= 2 => trimmed[..2],
            _ => trimmed
        };
    }
}
