namespace OutdoorGoNoGo.App.Data.PublicApi;

public abstract record AgencyFetchResult<T>
{
    public sealed record Ok(T Data) : AgencyFetchResult<T>;
    public sealed record Failed(string Agency, string Reason, int? StatusCode = null) : AgencyFetchResult<T>;
}

public sealed record KmaSpotObservation(double? WindMs, double? PrecipMmH, double? TempC, double? CoastalWaveM, bool WeatherWarning);

public static class PublicApiKeyNormalizer
{
    /// <summary>
    /// 공공데이터포털 Encoding 키(이미 % 포함)와 Decoding 키 모두 이중 인코딩 없이 쿼리스트링용 단일 인코딩으로 정규화합니다.
    /// </summary>
    public static string NormalizeForQuery(string rawKey)
    {
        var trimmed = rawKey.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return string.Empty;
        }

        return trimmed.Contains('%', StringComparison.Ordinal)
            ? trimmed
            : Uri.EscapeDataString(trimmed);
    }
}
