using System.Globalization;
using System.Text.Json;
using OutdoorGoNoGo.App.Domain;

namespace OutdoorGoNoGo.App.Data.PublicApi;

/// <summary>
/// 국립해양조사원(바다누리) 해안 거점 전용 파고 페처.
/// </summary>
public sealed class KhoaOceanFetcher(HttpClient httpClient, string serviceKey)
{
    public async Task<AgencyFetchResult<IReadOnlyDictionary<string, double?>>> FetchAsync(
        IReadOnlyList<Spot> spots,
        CancellationToken ct = default)
    {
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
                          $"?ServiceKey={Uri.EscapeDataString(serviceKey)}&ObsCode={Uri.EscapeDataString(station)}&ResultType=json";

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
