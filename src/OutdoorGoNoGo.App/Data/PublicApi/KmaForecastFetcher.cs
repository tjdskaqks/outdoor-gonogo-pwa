using System.Globalization;
using System.Text;
using System.Text.Json;
using OutdoorGoNoGo.App.Domain;

namespace OutdoorGoNoGo.App.Data.PublicApi;

public sealed class KmaForecastFetcher(HttpClient httpClient, string serviceKey)
{
    private static readonly TimeSpan KstOffset = TimeSpan.FromHours(9);
    private static readonly Encoding EucKr;

    static KmaForecastFetcher()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        EucKr = Encoding.GetEncoding(51949);
    }

    public static double? ParseNumericValue(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        if (!double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            return null;
        }

        // 기상청 결측 센티넬(-999, 999 등 |v| >= 900)만 null 처리, 영하 기온(-9C 등)은 정상 보존
        return value is <= -900.0 or >= 900.0 ? null : value;
    }

    public static double? ParsePrecipitation(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim();
        if (trimmed.Contains("없음", StringComparison.Ordinal) || trimmed == "0")
        {
            return 0.0;
        }

        if (trimmed.Contains("미만", StringComparison.Ordinal))
        {
            return 0.5;
        }

        if (trimmed.Contains("이상", StringComparison.Ordinal))
        {
            return 50.0;
        }

        var cleaned = trimmed.Replace("mm", "", StringComparison.OrdinalIgnoreCase).Trim();
        var tildeIndex = cleaned.IndexOf('~');
        if (tildeIndex > 0)
        {
            var left = cleaned[..tildeIndex].Trim();
            var right = cleaned[(tildeIndex + 1)..].Trim();
            if (double.TryParse(left, NumberStyles.Float, CultureInfo.InvariantCulture, out var low)
                && double.TryParse(right, NumberStyles.Float, CultureInfo.InvariantCulture, out var high))
            {
                return Math.Round((low + high) * 0.5, 1);
            }
        }

        return ParseNumericValue(cleaned);
    }

    public async Task<AgencyFetchResult<IReadOnlyDictionary<string, KmaSpotObservation>>> FetchAsync(
        IReadOnlyList<Spot> spots,
        DateTimeOffset targetHourUtc,
        CancellationToken ct = default)
    {
        var targetKst = targetHourUtc.ToOffset(KstOffset);
        var targetDate = targetKst.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var targetTime = targetKst.ToString("HH00", CultureInfo.InvariantCulture);
        var (baseDate, baseTime) = ResolveBaseDateTime(targetKst);

        Dictionary<(int Nx, int Ny), KmaSpotObservation> byGrid = [];
        try
        {
            foreach (var group in spots.GroupBy(static s => (s.Nx, s.Ny)))
            {
                ct.ThrowIfCancellationRequested();
                var (nx, ny) = group.Key;
                var url = $"https://apis.data.go.kr/1360000/VilageFcstInfoService_2.0/getVilageFcst" +
                          $"?serviceKey={Uri.EscapeDataString(serviceKey)}&numOfRows=300&pageNo=1&dataType=JSON" +
                          $"&base_date={baseDate}&base_time={baseTime}&nx={nx}&ny={ny}";

                using var response = await httpClient.GetAsync(url, ct);
                if (!response.IsSuccessStatusCode)
                {
                    var code = (int)response.StatusCode;
                    // 4xx/429 포함 비정상 응답 시 재시도 없이 즉시 Failed 반환(쿼터 보호)
                    return new AgencyFetchResult<IReadOnlyDictionary<string, KmaSpotObservation>>.Failed("KMA", $"HTTP {code}", code);
                }

                var payload = await ReadStringWithEucKrFallbackAsync(response, ct);
                var obs = ParseGridObservation(payload, targetDate, targetTime);
                byGrid[(nx, ny)] = obs;
            }

            Dictionary<string, KmaSpotObservation> bySpot = new(spots.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var spot in spots)
            {
                if (!byGrid.TryGetValue((spot.Nx, spot.Ny), out var raw))
                {
                    continue;
                }

                // 육상 격자에서 기상청 WAV=0/999 값을 파고로 오진하는 문제 원천 차단
                var sanitized = spot.Terrain == Terrain.Coastal
                    ? raw
                    : raw with { CoastalWaveM = null };
                bySpot[spot.Id] = sanitized;
            }

            return new AgencyFetchResult<IReadOnlyDictionary<string, KmaSpotObservation>>.Ok(bySpot);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new AgencyFetchResult<IReadOnlyDictionary<string, KmaSpotObservation>>.Failed("KMA", ex.Message);
        }
    }

    private static async Task<string> ReadStringWithEucKrFallbackAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        var charset = response.Content.Headers.ContentType?.CharSet;
        if (!string.IsNullOrWhiteSpace(charset)
            && (charset.Contains("euc-kr", StringComparison.OrdinalIgnoreCase)
                || charset.Contains("ks_c_5601", StringComparison.OrdinalIgnoreCase)
                || charset.Contains("cp949", StringComparison.OrdinalIgnoreCase)))
        {
            return EucKr.GetString(bytes);
        }

        try
        {
            var strictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
            return strictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return EucKr.GetString(bytes);
        }
    }

    private static KmaSpotObservation ParseGridObservation(string json, string targetDate, string targetTime)
    {
        double? wind = null;
        double? precip = null;
        double? temp = null;
        double? wave = null;

        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("response", out var resp)
            || !resp.TryGetProperty("body", out var body)
            || !body.TryGetProperty("items", out var items)
            || !items.TryGetProperty("item", out var itemArray)
            || itemArray.ValueKind != JsonValueKind.Array)
        {
            return new KmaSpotObservation(null, null, null, null, false);
        }

        foreach (var item in itemArray.EnumerateArray())
        {
            var fcstDate = item.TryGetProperty("fcstDate", out var fd) ? fd.GetString() : null;
            var fcstTime = item.TryGetProperty("fcstTime", out var ft) ? ft.GetString() : null;
            if (!string.Equals(fcstDate, targetDate, StringComparison.Ordinal)
                || !string.Equals(fcstTime, targetTime, StringComparison.Ordinal))
            {
                continue;
            }

            var category = item.TryGetProperty("category", out var cat) ? cat.GetString() : null;
            var value = item.TryGetProperty("fcstValue", out var val) ? val.GetString() : null;

            switch (category)
            {
                case "TMP":
                    temp = ParseNumericValue(value);
                    break;
                case "WSD":
                    wind = ParseNumericValue(value);
                    break;
                case "PCP":
                    precip = ParsePrecipitation(value);
                    break;
                case "WAV":
                    var parsedWave = ParseNumericValue(value);
                    if (parsedWave is > 0.0)
                    {
                        wave = parsedWave;
                    }
                    break;
            }
        }

        return new KmaSpotObservation(wind, precip, temp, wave, false);
    }

    private static (string BaseDate, string BaseTime) ResolveBaseDateTime(DateTimeOffset kst)
    {
        // 기상청 단기예보 발표 시각: 02, 05, 08, 11, 14, 17, 20, 23시 (+15분 지연 고려)
        var adjusted = kst.AddMinutes(-15);
        int[] baseHours = [23, 20, 17, 14, 11, 8, 5, 2];
        foreach (var bh in baseHours)
        {
            if (adjusted.Hour >= bh)
            {
                return (adjusted.ToString("yyyyMMdd", CultureInfo.InvariantCulture), $"{bh:00}00");
            }
        }

        var prevDay = adjusted.AddDays(-1);
        return (prevDay.ToString("yyyyMMdd", CultureInfo.InvariantCulture), "2300");
    }
}
