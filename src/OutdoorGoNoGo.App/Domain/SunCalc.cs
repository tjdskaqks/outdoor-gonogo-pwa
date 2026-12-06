namespace OutdoorGoNoGo.App.Domain;

/// <summary>
/// NOAA/Meeus 천문 수식 기반 로컬 일출·일몰 시각 계산기 (외부 천문연 API 호출 0건).
/// </summary>
public static class SunCalc
{
    private const double DegToRad = Math.PI / 180.0;
    private const double RadToDeg = 180.0 / Math.PI;
    private const double OfficialZenithDeg = 90.833; // 태양 반지름 + 대기 굴절(-0.833도)
    private static readonly TimeSpan KstOffset = TimeSpan.FromHours(9);

    public static (DateTimeOffset SunriseKst, DateTimeOffset SunsetKst) GetSunTimesKst(
        double lat,
        double lon,
        DateOnly dateKst)
    {
        var dayOfYear = dateKst.DayOfYear;
        var daysInYear = DateTime.IsLeapYear(dateKst.Year) ? 366.0 : 365.0;

        // Fractional year in radians at local noon (12:00 KST)
        var gamma = 2.0 * Math.PI / daysInYear * (dayOfYear - 1 + (12.0 - 12.0) / 24.0);

        // Equation of time (minutes)
        var eqTime = 229.18 * (
            0.000075
            + 0.001868 * Math.Cos(gamma)
            - 0.032077 * Math.Sin(gamma)
            - 0.014615 * Math.Cos(2.0 * gamma)
            - 0.040849 * Math.Sin(2.0 * gamma));

        // Solar declination angle (radians)
        var decl =
            0.006918
            - 0.399912 * Math.Cos(gamma)
            + 0.070257 * Math.Sin(gamma)
            - 0.006758 * Math.Cos(2.0 * gamma)
            + 0.000907 * Math.Sin(2.0 * gamma)
            - 0.002697 * Math.Cos(3.0 * gamma)
            + 0.00148 * Math.Sin(3.0 * gamma);

        var latRad = lat * DegToRad;
        var cosHa = (Math.Cos(OfficialZenithDeg * DegToRad) / (Math.Cos(latRad) * Math.Cos(decl)))
                    - Math.Tan(latRad) * Math.Tan(decl);
        cosHa = Math.Clamp(cosHa, -1.0, 1.0);

        var haDeg = Math.Acos(cosHa) * RadToDeg;

        // UTC minutes from midnight: 720 - 4*(lon +/- ha) - eqTime, then +540 min for KST (UTC+9)
        var sunriseKstMinutes = 720.0 - 4.0 * (lon + haDeg) - eqTime + 540.0;
        var sunsetKstMinutes = 720.0 - 4.0 * (lon - haDeg) - eqTime + 540.0;

        var midnightKst = new DateTimeOffset(dateKst.Year, dateKst.Month, dateKst.Day, 0, 0, 0, KstOffset);
        return (
            midnightKst.AddMinutes(Math.Round(sunriseKstMinutes)),
            midnightKst.AddMinutes(Math.Round(sunsetKstMinutes))
        );
    }
}
