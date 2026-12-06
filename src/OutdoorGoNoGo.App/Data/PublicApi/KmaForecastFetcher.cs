using System.Globalization;
using System.Text;
using System.Text.Json;
using OutdoorGoNoGo.App.Domain;

namespace OutdoorGoNoGo.App.Data.PublicApi;

public sealed class KmaForecastFetcher(HttpClient httpClient, string serviceKey, TimeProvider? timeProvider = null)
{
    private static readonly TimeSpan KstOffset = TimeSpan.FromHours(9);
    private static readonly TimeSpan CacheWindow = TimeSpan.FromMinutes(50);
    private static readonly TimeSpan FailureCooldown = TimeSpan.FromMinutes(10);
    private static readonly Encoding EucKr;

    private readonly string _encodedKey = PublicApiKeyNormalizer.NormalizeForQuery(serviceKey);
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    private readonly Lock _cacheLock = new();
    private readonly Dictionary<(int Nx, int Ny), CachedGridForecast> _gridCache = [];
    private DateTimeOffset _lastFailedAt = DateTimeOffset.MinValue;
    private AgencyFetchResult<IReadOnlyDictionary<string, KmaSpotObservation>>.Failed? _lastFailure;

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
        var nowUtc = _timeProvider.GetUtcNow();
        using (_cacheLock.EnterScope())
        {
            if (_lastFailure is not null && nowUtc - _lastFailedAt < FailureCooldown)
            {
                return _lastFailure;
            }
        }

        var targetKst = targetHourUtc.ToOffset(KstOffset);
        var targetDate = targetKst.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var targetTime = targetKst.ToString("HH00", CultureInfo.InvariantCulture);
        var (baseDate, baseTime) = ResolveBaseDateTime(nowUtc.ToOffset(KstOffset));

        Dictionary<(int Nx, int Ny), KmaSpotObservation> byGrid = [];
        try
        {
            foreach (var group in spots.GroupBy(static s => (s.Nx, s.Ny)))
            {
                ct.ThrowIfCancellationRequested();
                var gridKey = group.Key;

                Dictionary<(string Date, string Time), KmaSpotObservation>? slots = null;
                using (_cacheLock.EnterScope())
                {
                    if (_gridCache.TryGetValue(gridKey, out var cached) && nowUtc - cached.FetchedAt < CacheWindow)
                    {
                        slots = cached.Slots;
                    }
                }

                if (slots is null)
                {
                    // 1회 호출로 향후 48~72시간 예보 전체(numOfRows=700)를 받아 격자당 호출을 1회로 압축
                    var url = $"https://apis.data.go.kr/1360000/VilageFcstInfoService_2.0/getVilageFcst" +
                              $"?serviceKey={_encodedKey}&numOfRows=700&pageNo=1&dataType=JSON" +
                              $"&base_date={baseDate}&base_time={baseTime}&nx={gridKey.Nx}&ny={gridKey.Ny}";

                    using var response = await httpClient.GetAsync(url, ct);
                    if (!response.IsSuccessStatusCode)
                    {
                        var code = (int)response.StatusCode;
                        var failed = new AgencyFetchResult<IReadOnlyDictionary<string, KmaSpotObservation>>.Failed("KMA", $"HTTP {code}", code);
                        using (_cacheLock.EnterScope())
                        {
                            _lastFailedAt = nowUtc;
                            _lastFailure = failed;
                        }

                        return failed;
                    }

                    var payload = await ReadStringWithEucKrFallbackAsync(response, ct);
                    slots = ParseAllSlots(payload);

                    using (_cacheLock.EnterScope())
                    {
                        _gridCache[gridKey] = new CachedGridForecast(nowUtc, slots);
                    }
                }

                byGrid[gridKey] = slots.TryGetValue((targetDate, targetTime), out var matched)
                    ? matched
                    : new KmaSpotObservation(null, null, null, null, false);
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

    private static Dictionary<(string Date, string Time), KmaSpotObservation> ParseAllSlots(string json)
    {
        Dictionary<(string Date, string Time), MutableSlot> tempSlots = [];

        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("response", out var resp)
            || !resp.TryGetProperty("body", out var body)
            || !body.TryGetProperty("items", out var items)
            || !items.TryGetProperty("item", out var itemArray)
            || itemArray.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        foreach (var item in itemArray.EnumerateArray())
        {
            var fcstDate = item.TryGetProperty("fcstDate", out var fd) ? fd.GetString() : null;
            var fcstTime = item.TryGetProperty("fcstTime", out var ft) ? ft.GetString() : null;
            if (string.IsNullOrWhiteSpace(fcstDate) || string.IsNullOrWhiteSpace(fcstTime))
            {
                continue;
            }

            var key = (fcstDate, fcstTime);
            if (!tempSlots.TryGetValue(key, out var slot))
            {
                slot = new MutableSlot();
                tempSlots[key] = slot;
            }

            var category = item.TryGetProperty("category", out var cat) ? cat.GetString() : null;
            var value = item.TryGetProperty("fcstValue", out var val) ? val.GetString() : null;

            switch (category)
            {
                case "TMP":
                    slot.Temp = ParseNumericValue(value);
                    break;
                case "WSD":
                    slot.Wind = ParseNumericValue(value);
                    break;
                case "PCP":
                    slot.Precip = ParsePrecipitation(value);
                    break;
                case "WAV":
                    var parsedWave = ParseNumericValue(value);
                    if (parsedWave is > 0.0)
                    {
                        slot.Wave = parsedWave;
                    }
                    break;
            }
        }

        Dictionary<(string Date, string Time), KmaSpotObservation> results = new(tempSlots.Count);
        foreach (var (key, slot) in tempSlots)
        {
            results[key] = new KmaSpotObservation(slot.Wind, slot.Precip, slot.Temp, slot.Wave, false);
        }

        return results;
    }

    private static (string BaseDate, string BaseTime) ResolveBaseDateTime(DateTimeOffset kst)
    {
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

    private sealed record CachedGridForecast(DateTimeOffset FetchedAt, Dictionary<(string Date, string Time), KmaSpotObservation> Slots);

    private sealed class MutableSlot
    {
        public double? Wind;
        public double? Precip;
        public double? Temp;
        public double? Wave;
    }
}
