using OutdoorGoNoGo.App.Domain;

namespace OutdoorGoNoGo.App.Data;

public sealed class SimulatedConditionSource(TimeProvider timeProvider) : IConditionSource
{
    private static readonly TimeSpan KstOffset = TimeSpan.FromHours(9);

    public Task<IReadOnlyList<ConditionSnapshot>> FetchAsync(DateTimeOffset hour, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var utc = hour.UtcDateTime;
        var normalizedTarget = new DateTimeOffset(utc.Year, utc.Month, utc.Day, utc.Hour, 0, 0, TimeSpan.Zero);
        var fetchedAt = timeProvider.GetUtcNow();
        var kst = normalizedTarget.ToOffset(KstOffset);

        var spots = SpotCatalog.All;
        var results = new ConditionSnapshot[spots.Count];

        for (var i = 0; i < spots.Count; i++)
        {
            results[i] = BuildSnapshot(spots[i], normalizedTarget, kst, fetchedAt);
        }

        return Task.FromResult<IReadOnlyList<ConditionSnapshot>>(results);
    }

    private static ConditionSnapshot BuildSnapshot(
        Spot spot,
        DateTimeOffset targetUtc,
        DateTimeOffset targetKst,
        DateTimeOffset fetchedAt)
    {
        var seed = ComputeSeed(spot.Id, targetUtc);
        var u1 = NextUnit(ref seed);
        var u2 = NextUnit(ref seed);
        var u3 = NextUnit(ref seed);
        var u4 = NextUnit(ref seed);
        var u5 = NextUnit(ref seed);
        var u6 = NextUnit(ref seed);

        // Seasonal baseline temperature for Korea (Jan ~-1C, Aug ~27C)
        var seasonalTemp = 13.0 - 14.0 * Math.Cos(2.0 * Math.PI * (targetKst.DayOfYear - 15) / 365.0);
        var diurnalOffset = -4.0 * Math.Cos(2.0 * Math.PI * (targetKst.Hour - 5) / 24.0);
        var latitudeAdjustment = (36.5 - spot.Lat) * 1.1;
        var terrainTempOffset = spot.Terrain == Terrain.Mountain ? -3.5 : 0.0;
        var tempC = Math.Round(seasonalTemp + diurnalOffset + latitudeAdjustment + terrainTempOffset + (u1 - 0.5) * 4.0, 1);

        // Wind speed (m/s): mostly calm, occasional gusty spots
        var terrainWindBoost = spot.Terrain switch
        {
            Terrain.Coastal => 1.8,
            Terrain.Mountain => 1.5,
            _ => 0.0
        };
        var windRaw = 1.8 + Math.Pow(u2, 1.8) * 9.5 + terrainWindBoost;
        var windMs = Math.Round(windRaw, 1);

        // Wave height (m): Coastal only
        double? waveM = spot.Terrain == Terrain.Coastal
            ? Math.Round(0.3 + Math.Pow(u3, 1.7) * 1.6, 2)
            : null;

        // Precipitation (mm/h): ~75% dry, ~25% light to moderate rain
        var precipMmH = u4 < 0.74
            ? 0.0
            : Math.Round(Math.Pow((u4 - 0.74) / 0.26, 1.6) * 8.5, 1);

        // PM2.5 (ug/m3): slightly higher in urban/winter
        var winterDustBoost = targetKst.Month is 12 or 1 or 2 or 3 or 4 ? 8.0 : 0.0;
        var urbanBoost = spot.Terrain == Terrain.Urban ? 6.0 : 0.0;
        var pm25 = Math.Round(10.0 + Math.Pow(u5, 1.7) * 48.0 + winterDustBoost + urbanBoost, 0);

        // Fire risk index (0~100): higher in dry spring/autumn, lower if raining
        var drySeasonBoost = targetKst.Month is 2 or 3 or 4 or 5 or 11 ? 22.0 : 0.0;
        var rainSuppression = precipMmH > 0.5 ? -30.0 : 0.0;
        var fireRisk = (int)Math.Clamp(Math.Round(30.0 + u6 * 42.0 + drySeasonBoost + rainSuppression), 10, 95);

        // Rare severe weather warning (~2%)
        var warning = windMs > 12.5 && precipMmH > 6.0;

        // Approximate KST sunset by day of year and latitude
        var sunset = ApproximateSunsetKst(targetKst, spot.Lat);

        return new ConditionSnapshot(
            spot.Id,
            targetUtc,
            fetchedAt,
            windMs,
            waveM,
            precipMmH,
            pm25,
            fireRisk,
            tempC,
            warning,
            sunset);
    }

    private static DateTimeOffset ApproximateSunsetKst(DateTimeOffset targetKst, double lat)
    {
        // Solstice curve: Dec 21 (~17:18 KST) to Jun 21 (~19:56 KST) at 37.5N
        var angle = 2.0 * Math.PI * (targetKst.DayOfYear - 172) / 365.0;
        var latFactor = 1.0 + (lat - 36.5) * 0.035;
        var minutesAfterMidnight = 18.0 * 60.0 + 35.0 + 78.0 * latFactor * Math.Cos(angle);
        var roundedMinutes = (int)Math.Round(minutesAfterMidnight);
        var dateStart = new DateTimeOffset(targetKst.Year, targetKst.Month, targetKst.Day, 0, 0, 0, KstOffset);
        return dateStart.AddMinutes(roundedMinutes);
    }

    private static uint ComputeSeed(string spotId, DateTimeOffset targetUtc)
    {
        const uint fnvOffset = 2166136261u;
        const uint fnvPrime = 16777619u;

        var hash = fnvOffset;
        foreach (var ch in spotId)
        {
            hash ^= ch;
            hash *= fnvPrime;
        }

        // Mix 3-hour block + day so consecutive hours shift smoothly yet vary across days
        var timeBucket = (uint)(targetUtc.ToUnixTimeSeconds() / 3600);
        hash ^= timeBucket;
        hash *= fnvPrime;
        hash ^= hash >> 16;
        return hash == 0 ? 1u : hash;
    }

    private static double NextUnit(ref uint state)
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return (state & 0x00FFFFFF) / (double)0x01000000;
    }
}
