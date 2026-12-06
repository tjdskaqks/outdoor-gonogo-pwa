namespace OutdoorGoNoGo.App.Domain;

public enum Activity
{
    Fishing,
    Camping,
    Hiking,
    Running,
}

public enum Terrain
{
    Coastal,
    Inland,
    Mountain,
    Urban,
}

public enum Freshness
{
    Fresh,
    Estimated,
    Stale,
    Missing,
}

public enum Verdict
{
    Go = 0,
    Caution = 1,
    NoGo = 2,
}

public enum Metric
{
    Wind,
    Wave,
    Precip,
    Pm25,
    FireRisk,
    Temperature,
    Daylight,
    Warning,
    DataDelay,
}

public sealed record Spot(
    string Id,
    string Name,
    double Lat,
    double Lon,
    Terrain Terrain,
    int Nx,
    int Ny,
    string SidoName,
    string AirStation,
    string? OceanStation);

public sealed record ConditionSnapshot(
    string SpotId,
    DateTimeOffset TargetTime,
    DateTimeOffset FetchedAt,
    double? WindMs,
    double? WaveM,
    double? PrecipMmH,
    double? Pm25,
    int? FireRiskIndex,
    double? TempC,
    bool WeatherWarning,
    DateTimeOffset? Sunset,
    bool IsEstimated = false);

public sealed record LimitingFactor(
    Metric Metric,
    Verdict Level,
    double? Value,
    string MessageKo);

public sealed record VerdictReport(
    Verdict Verdict,
    IReadOnlyList<LimitingFactor> TopFactors,
    Freshness Freshness,
    IReadOnlyList<Metric> MissingMetrics);
