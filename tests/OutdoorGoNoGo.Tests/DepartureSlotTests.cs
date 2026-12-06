using OutdoorGoNoGo.App.Domain;

namespace OutdoorGoNoGo.Tests;

public sealed class DepartureSlotTests
{
    // 2026-05-10 09:30 KST = 2026-05-10 00:30 UTC
    private static readonly DateTimeOffset MorningUtc = new(2026, 5, 10, 0, 30, 0, TimeSpan.Zero);

    // 2026-05-10 16:00 KST = 2026-05-10 07:00 UTC
    private static readonly DateTimeOffset LateAfternoonUtc = new(2026, 5, 10, 7, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("now", 10, 9, 30)]
    [InlineData("today15", 10, 15, 0)]
    [InlineData("tomorrow06", 11, 6, 0)]
    [InlineData("tomorrow09", 11, 9, 0)]
    [InlineData("tomorrow14", 11, 14, 0)]
    [InlineData("unknown", 10, 9, 30)]
    public void ResolveKst_MapsEachSlotToExpectedKstTime(string slug, int expectedDay, int expectedHour, int expectedMinute)
    {
        var result = DepartureSlot.ResolveKst(slug, MorningUtc);

        Assert.Equal(TimeSpan.FromHours(9), result.Offset);
        Assert.Equal(expectedDay, result.Day);
        Assert.Equal(expectedHour, result.Hour);
        Assert.Equal(expectedMinute, result.Minute);
    }

    [Fact]
    public void GetOptions_Morning_ReturnsAllFiveSlotsInOrder()
    {
        var options = DepartureSlot.GetOptions(MorningUtc);

        Assert.Equal(5, options.Count);
        Assert.Equal(["now", "today15", "tomorrow06", "tomorrow09", "tomorrow14"], options.Select(static o => o.Slug));
    }

    [Fact]
    public void After1500Kst_ExcludesToday15FromOptions_AndResolvesToday15ToNow()
    {
        var options = DepartureSlot.GetOptions(LateAfternoonUtc);

        Assert.Equal(4, options.Count);
        Assert.Equal(["now", "tomorrow06", "tomorrow09", "tomorrow14"], options.Select(static o => o.Slug));

        var resolved = DepartureSlot.ResolveKst("today15", LateAfternoonUtc);
        Assert.Equal(LateAfternoonUtc.ToOffset(TimeSpan.FromHours(9)), resolved);
        Assert.Equal("now", DepartureSlot.NormalizeSlug("today15", LateAfternoonUtc));
    }

    [Theory]
    [InlineData("fishing", Activity.Fishing)]
    [InlineData("camping", Activity.Camping)]
    [InlineData("hiking", Activity.Hiking)]
    [InlineData("running", Activity.Running)]
    [InlineData("HIKING", Activity.Hiking)]
    public void Labels_TryParseActivity_ParsesValidSlugs(string slug, Activity expected)
    {
        var ok = Labels.TryParseActivity(slug, out var actual);

        Assert.True(ok);
        Assert.Equal(expected, actual);
    }
}
