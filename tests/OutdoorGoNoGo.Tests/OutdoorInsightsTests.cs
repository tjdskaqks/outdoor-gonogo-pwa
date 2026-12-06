using Microsoft.Data.Sqlite;
using OutdoorGoNoGo.App.Data;
using OutdoorGoNoGo.App.Domain;

namespace OutdoorGoNoGo.Tests;

public sealed class OutdoorInsightsTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"outdoor-insights-{Guid.NewGuid():N}.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath)) File.Delete(_dbPath);
        if (File.Exists(_dbPath + "-wal")) File.Delete(_dbPath + "-wal");
        if (File.Exists(_dbPath + "-shm")) File.Delete(_dbPath + "-shm");
    }

    [Fact]
    public void LunarTide_CalculatesValidWaterNumberAndPhaseAcrossSynodicMonth()
    {
        var start = new DateOnly(2026, 12, 1);
        HashSet<string> labels = [];
        for (var i = 0; i < 30; i++)
        {
            var info = LunarTide.GetTideInfo(start.AddDays(i));
            Assert.InRange(info.MoonAgeDays, 0.0, 29.6);
            Assert.False(string.IsNullOrWhiteSpace(info.TideLabelKo));
            Assert.False(string.IsNullOrWhiteSpace(info.FlowStrengthKo));
            labels.Add(info.TideLabelKo);
        }

        Assert.Contains("조금", labels);
        Assert.Contains("무시", labels);
        Assert.Contains("7물 (사리)", labels);
    }

    [Fact]
    public void TimelineAnalyzer_FindsLongestContiguousGoGoldenWindow()
    {
        var spot = SpotCatalog.ById["seoul-yeouido"];
        var nowUtc = new DateTimeOffset(2026, 5, 10, 0, 0, 0, TimeSpan.Zero); // 09:00 KST
        var kst = TimeSpan.FromHours(9);

        List<ConditionSnapshot> snaps = [];
        // Hours 0..1: NoGo (wind 14), Hours 2..5: Go (4 hours), Hour 6: Caution (wind 9), Hours 7..12: Go (6 hours -> Best!)
        for (var h = 0; h <= 12; h++)
        {
            var wind = h switch
            {
                <= 1 => 14.0,
                6 => 9.5,
                _ => 3.0
            };
            snaps.Add(new ConditionSnapshot(spot.Id, nowUtc.AddHours(h), nowUtc, wind, null, 0.0, 12.0, 25, 18.0, false, nowUtc.AddHours(10)));
        }

        var result = TimelineAnalyzer.Analyze(Activity.Running, spot, snaps, nowUtc.ToOffset(kst), nowUtc);

        Assert.Equal(13, result.Points.Count);
        Assert.NotNull(result.BestWindow);
        Assert.Equal(Verdict.Go, result.BestWindow.Level);
        Assert.Equal(6, result.BestWindow.DurationHours);
        Assert.Equal(nowUtc.AddHours(7).ToOffset(kst), result.BestWindow.StartKst);
    }

    [Fact]
    public void TimelineAnalyzer_IncludesEndDateInGoldenWindowSummaryWhenSpanningMultipleDays()
    {
        var spot = SpotCatalog.ById["busan-haeundae"];
        var nowUtc = new DateTimeOffset(2026, 12, 7, 11, 0, 0, TimeSpan.Zero); // 20:00 KST
        var kst = TimeSpan.FromHours(9);

        List<ConditionSnapshot> snaps = [];
        for (var h = 0; h < 26; h++)
        {
            snaps.Add(new ConditionSnapshot(spot.Id, nowUtc.AddHours(h), nowUtc, 2.5, 0.4, 0.0, 12.0, 20, 10.0, false, nowUtc.AddHours(6)));
        }

        var result = TimelineAnalyzer.Analyze(Activity.Fishing, spot, snaps, nowUtc.ToOffset(kst), nowUtc);

        Assert.NotNull(result.BestWindow);
        Assert.Equal(26, result.BestWindow.DurationHours);
        Assert.Contains("12/07 20:00 ~ 12/08 22:00 (26시간 연속)", result.BestWindow.SummaryKo, StringComparison.Ordinal);
    }

    [Fact]
    public void TimelineAnalyzer_BuildsActivitySpecificBriefingsForCampingAndHikingAndFishing()
    {
        var kst = TimeSpan.FromHours(9);
        var nowUtc = new DateTimeOffset(2026, 12, 6, 1, 0, 0, TimeSpan.Zero); // 10:00 KST
        var depKst = nowUtc.ToOffset(kst);

        // Camping night cold check (-7C at night -> 동계 침낭 추천)
        var campSpot = SpotCatalog.ById["gyeonggi-jaraseom"];
        List<ConditionSnapshot> campSnaps = [];
        for (var h = 0; h < 24; h++)
        {
            var target = nowUtc.AddHours(h);
            var hourKst = target.ToOffset(kst).Hour;
            var temp = hourKst is >= 21 or <= 6 ? -7.0 : 4.0;
            campSnaps.Add(new ConditionSnapshot(campSpot.Id, target, nowUtc, 3.5, null, 0.0, 15.0, 30, temp, false, nowUtc.AddHours(7)));
        }

        var campSummary = TimelineAnalyzer.Analyze(Activity.Camping, campSpot, campSnaps, depKst, nowUtc);
        Assert.Contains("동계", campSummary.Briefing.GearTipKo, StringComparison.Ordinal);
        Assert.Contains("-7", campSummary.Briefing.PrimaryMetricValue, StringComparison.Ordinal);

        // Hiking sunrise/sunset + descent deadline (90 min before sunset)
        var hikeSpot = SpotCatalog.ById["seoul-bukhansan"];
        var hikeSummary = TimelineAnalyzer.Analyze(Activity.Hiking, hikeSpot, campSnaps, depKst, nowUtc);
        Assert.NotNull(hikeSummary.Briefing.SunriseKst);
        Assert.NotNull(hikeSummary.Briefing.SunsetKst);
        Assert.NotNull(hikeSummary.Briefing.DescentDeadlineKst);
        Assert.Equal(hikeSummary.Briefing.SunsetKst.Value.AddMinutes(-90), hikeSummary.Briefing.DescentDeadlineKst.Value);

        // Fishing includes LunarTide
        var fishSpot = SpotCatalog.ById["busan-haeundae"];
        var fishSummary = TimelineAnalyzer.Analyze(Activity.Fishing, fishSpot, campSnaps, depKst, nowUtc);
        Assert.NotNull(fishSummary.Briefing.Tide);
    }

    [Fact]
    public async Task SqliteSnapshotStore_GetRangeAsync_ReturnsOrderedSnapshotsInWindow()
    {
        using var store = new SqliteSnapshotStore(_dbPath);
        await store.EnsureInitializedAsync();

        var baseUtc = new DateTimeOffset(2026, 5, 10, 0, 0, 0, TimeSpan.Zero);
        List<ConditionSnapshot> batch = [];
        for (var h = 0; h < 10; h++)
        {
            batch.Add(new ConditionSnapshot("seoul-bukhansan", baseUtc.AddHours(h), baseUtc, 2.0 + h * 0.5, null, 0.0, 15.0, 20, 15.0 + h, false, baseUtc.AddHours(10)));
        }

        await store.UpsertAsync(batch);

        var range = await store.GetRangeAsync("seoul-bukhansan", baseUtc.AddHours(2), baseUtc.AddHours(6));

        Assert.Equal(5, range.Count);
        Assert.Equal(baseUtc.AddHours(2), range[0].TargetTime);
        Assert.Equal(baseUtc.AddHours(6), range[^1].TargetTime);
    }
}
