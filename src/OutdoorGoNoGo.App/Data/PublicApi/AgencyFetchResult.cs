namespace OutdoorGoNoGo.App.Data.PublicApi;

public abstract record AgencyFetchResult<T>
{
    public sealed record Ok(T Data) : AgencyFetchResult<T>;
    public sealed record Failed(string Agency, string Reason, int? StatusCode = null) : AgencyFetchResult<T>;
}

public sealed record KmaSpotObservation(double? WindMs, double? PrecipMmH, double? TempC, double? CoastalWaveM, bool WeatherWarning);
