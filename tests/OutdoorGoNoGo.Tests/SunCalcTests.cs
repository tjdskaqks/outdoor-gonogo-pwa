using OutdoorGoNoGo.App.Domain;

namespace OutdoorGoNoGo.Tests;

public sealed class SunCalcTests
{
    [Fact]
    public void Seoul_SummerSolstice_SunsetAround1955Kst()
    {
        var (sunrise, sunset) = SunCalc.GetSunTimesKst(37.5665, 126.9780, new DateOnly(2026, 6, 21));

        Assert.Equal(TimeSpan.FromHours(9), sunset.Offset);
        Assert.InRange(sunrise.Hour * 60 + sunrise.Minute, 5 * 60 + 5, 5 * 60 + 20);
        Assert.InRange(sunset.Hour * 60 + sunset.Minute, 19 * 60 + 50, 20 * 60 + 5);
    }

    [Fact]
    public void Seoul_WinterSolstice_SunsetAround1717Kst()
    {
        var (sunrise, sunset) = SunCalc.GetSunTimesKst(37.5665, 126.9780, new DateOnly(2026, 12, 21));

        Assert.InRange(sunrise.Hour * 60 + sunrise.Minute, 7 * 60 + 35, 7 * 60 + 52);
        Assert.InRange(sunset.Hour * 60 + sunset.Minute, 17 * 60 + 12, 17 * 60 + 25);
    }

    [Fact]
    public void Seoul_SpringEquinox_SunsetAround1844Kst()
    {
        var (_, sunset) = SunCalc.GetSunTimesKst(37.5665, 126.9780, new DateOnly(2026, 3, 20));

        Assert.InRange(sunset.Hour * 60 + sunset.Minute, 18 * 60 + 38, 18 * 60 + 52);
    }

    [Fact]
    public void EastCoastSokcho_HasEarlierSunsetThanSeoul()
    {
        var date = new DateOnly(2026, 5, 10);
        var (_, seoulSunset) = SunCalc.GetSunTimesKst(37.5665, 126.9780, date);
        var (_, sokchoSunset) = SunCalc.GetSunTimesKst(38.1846, 128.6064, date);

        Assert.True(sokchoSunset < seoulSunset);
    }
}
