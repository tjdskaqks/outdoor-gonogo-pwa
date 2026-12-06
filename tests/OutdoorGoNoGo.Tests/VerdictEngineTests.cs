using OutdoorGoNoGo.App.Domain;

namespace OutdoorGoNoGo.Tests;

public sealed class VerdictEngineTests
{
    private static readonly DateTimeOffset BaseNow = new(2026, 5, 10, 9, 0, 0, TimeSpan.FromHours(9));
    private static readonly DateTimeOffset BaseDeparture = BaseNow;
    private static readonly DateTimeOffset SafeSunset = BaseNow.AddHours(10);

    private static readonly Spot CoastalSpot = new(
        "busan-haeundae", "해운대 방파제", 35.1587, 129.1604, Terrain.Coastal, 99, 75, "부산", "해운대구", "DT_0005");

    private static readonly Spot InlandSpot = new(
        "chungju-lake", "충주호", 36.9910, 127.9260, Terrain.Inland, 76, 114, "충북", "충주", null);

    private static readonly Spot MountainSpot = new(
        "seoul-bukhansan", "북한산", 37.6584, 126.9780, Terrain.Mountain, 60, 128, "서울", "은평구", null);

    private static readonly Spot UrbanSpot = new(
        "seoul-hangang-yeouido", "여의도 한강공원", 37.5284, 126.9341, Terrain.Urban, 59, 126, "서울", "영등포구", null);

    private static ConditionSnapshot CalmSnapshot(
        string spotId = "seoul-bukhansan",
        DateTimeOffset? fetchedAt = null,
        double? windMs = 3.0,
        double? waveM = 0.5,
        double? precipMmH = 0.0,
        double? pm25 = 15.0,
        int? fireRiskIndex = 30,
        double? tempC = 18.0,
        bool weatherWarning = false,
        DateTimeOffset? sunset = null) =>
        new(
            spotId,
            BaseDeparture,
            fetchedAt ?? BaseNow.AddMinutes(-20),
            windMs,
            waveM,
            precipMmH,
            pm25,
            fireRiskIndex,
            tempC,
            weatherWarning,
            sunset ?? SafeSunset);

    [Theory]
    [InlineData(Activity.Fishing)]
    [InlineData(Activity.Camping)]
    [InlineData(Activity.Hiking)]
    [InlineData(Activity.Running)]
    public void CalmConditions_ReturnsGo_WithFreshStatus(Activity activity)
    {
        var spot = activity == Activity.Fishing ? CoastalSpot : MountainSpot;
        var report = VerdictEngine.Evaluate(activity, spot, CalmSnapshot(spot.Id), BaseDeparture, BaseNow);

        Assert.Equal(Verdict.Go, report.Verdict);
        Assert.Equal(Freshness.Fresh, report.Freshness);
        Assert.Empty(report.TopFactors);
        Assert.Empty(report.MissingMetrics);
    }

    [Theory]
    [InlineData(Activity.Fishing, 7.0, Verdict.Go)]
    [InlineData(Activity.Fishing, 7.1, Verdict.Caution)]
    [InlineData(Activity.Fishing, 10.0, Verdict.Caution)]
    [InlineData(Activity.Fishing, 10.1, Verdict.NoGo)]
    [InlineData(Activity.Camping, 7.0, Verdict.Go)]
    [InlineData(Activity.Camping, 7.1, Verdict.Caution)]
    [InlineData(Activity.Camping, 10.0, Verdict.Caution)]
    [InlineData(Activity.Camping, 10.1, Verdict.NoGo)]
    [InlineData(Activity.Hiking, 8.0, Verdict.Go)]
    [InlineData(Activity.Hiking, 8.1, Verdict.Caution)]
    [InlineData(Activity.Hiking, 12.0, Verdict.Caution)]
    [InlineData(Activity.Hiking, 12.1, Verdict.NoGo)]
    [InlineData(Activity.Running, 8.0, Verdict.Go)]
    [InlineData(Activity.Running, 8.1, Verdict.Caution)]
    [InlineData(Activity.Running, 12.0, Verdict.Caution)]
    [InlineData(Activity.Running, 12.1, Verdict.NoGo)]
    public void WindThresholds_EvaluatedAtExactBoundaries(Activity activity, double windMs, Verdict expected)
    {
        var spot = activity == Activity.Fishing ? CoastalSpot : UrbanSpot;
        var report = VerdictEngine.Evaluate(activity, spot, CalmSnapshot(spot.Id, windMs: windMs), BaseDeparture, BaseNow);

        Assert.Equal(expected, report.Verdict);
        if (expected != Verdict.Go)
        {
            Assert.Contains(report.TopFactors, f => f.Metric == Metric.Wind && f.Level == expected);
        }
    }

    [Theory]
    [InlineData(1.0, Verdict.Go)]
    [InlineData(1.01, Verdict.Caution)]
    [InlineData(1.5, Verdict.Caution)]
    [InlineData(1.51, Verdict.NoGo)]
    public void WaveThresholds_ApplyToCoastalFishing(double waveM, Verdict expected)
    {
        var report = VerdictEngine.Evaluate(Activity.Fishing, CoastalSpot, CalmSnapshot(CoastalSpot.Id, waveM: waveM), BaseDeparture, BaseNow);

        Assert.Equal(expected, report.Verdict);
    }

    [Fact]
    public void InlandFishing_IgnoresWaveHeightAndNullWave()
    {
        var highWaveReport = VerdictEngine.Evaluate(Activity.Fishing, InlandSpot, CalmSnapshot(InlandSpot.Id, waveM: 3.5), BaseDeparture, BaseNow);
        var nullWaveReport = VerdictEngine.Evaluate(Activity.Fishing, InlandSpot, CalmSnapshot(InlandSpot.Id, waveM: null), BaseDeparture, BaseNow);

        Assert.Equal(Verdict.Go, highWaveReport.Verdict);
        Assert.Equal(Verdict.Go, nullWaveReport.Verdict);
        Assert.Empty(nullWaveReport.MissingMetrics);
    }

    [Theory]
    [InlineData(Activity.Fishing, 2.0, Verdict.Go)]
    [InlineData(Activity.Fishing, 2.1, Verdict.Caution)]
    [InlineData(Activity.Fishing, 10.0, Verdict.Caution)]
    [InlineData(Activity.Fishing, 10.1, Verdict.NoGo)]
    [InlineData(Activity.Camping, 3.0, Verdict.Go)]
    [InlineData(Activity.Camping, 3.1, Verdict.Caution)]
    [InlineData(Activity.Camping, 10.0, Verdict.Caution)]
    [InlineData(Activity.Camping, 10.1, Verdict.NoGo)]
    [InlineData(Activity.Hiking, 1.0, Verdict.Go)]
    [InlineData(Activity.Hiking, 1.1, Verdict.Caution)]
    [InlineData(Activity.Hiking, 5.0, Verdict.Caution)]
    [InlineData(Activity.Hiking, 5.1, Verdict.NoGo)]
    [InlineData(Activity.Running, 1.0, Verdict.Go)]
    [InlineData(Activity.Running, 1.1, Verdict.Caution)]
    [InlineData(Activity.Running, 5.0, Verdict.Caution)]
    [InlineData(Activity.Running, 5.1, Verdict.NoGo)]
    public void PrecipThresholds_EvaluatedAtExactBoundaries(Activity activity, double precip, Verdict expected)
    {
        var spot = activity == Activity.Fishing ? CoastalSpot : MountainSpot;
        var report = VerdictEngine.Evaluate(activity, spot, CalmSnapshot(spot.Id, precipMmH: precip), BaseDeparture, BaseNow);

        Assert.Equal(expected, report.Verdict);
    }

    [Theory]
    [InlineData(Activity.Fishing, 35.0, Verdict.Go)]
    [InlineData(Activity.Fishing, 35.1, Verdict.Caution)]
    [InlineData(Activity.Fishing, 75.0, Verdict.Caution)]
    [InlineData(Activity.Fishing, 75.1, Verdict.NoGo)]
    [InlineData(Activity.Camping, 35.0, Verdict.Go)]
    [InlineData(Activity.Camping, 35.1, Verdict.Caution)]
    [InlineData(Activity.Camping, 75.0, Verdict.Caution)]
    [InlineData(Activity.Camping, 75.1, Verdict.NoGo)]
    [InlineData(Activity.Hiking, 35.0, Verdict.Go)]
    [InlineData(Activity.Hiking, 35.1, Verdict.Caution)]
    [InlineData(Activity.Hiking, 75.0, Verdict.Caution)]
    [InlineData(Activity.Hiking, 75.1, Verdict.NoGo)]
    [InlineData(Activity.Running, 25.0, Verdict.Go)]
    [InlineData(Activity.Running, 25.1, Verdict.Caution)]
    [InlineData(Activity.Running, 50.0, Verdict.Caution)]
    [InlineData(Activity.Running, 50.1, Verdict.NoGo)]
    public void Pm25Thresholds_EvaluatedAtExactBoundaries(Activity activity, double pm25, Verdict expected)
    {
        var spot = activity == Activity.Fishing ? CoastalSpot : UrbanSpot;
        var report = VerdictEngine.Evaluate(activity, spot, CalmSnapshot(spot.Id, pm25: pm25), BaseDeparture, BaseNow);

        Assert.Equal(expected, report.Verdict);
    }

    [Theory]
    [InlineData(Activity.Camping, 65, Verdict.Go)]
    [InlineData(Activity.Camping, 66, Verdict.Caution)]
    [InlineData(Activity.Camping, 85, Verdict.Caution)]
    [InlineData(Activity.Camping, 86, Verdict.NoGo)]
    [InlineData(Activity.Hiking, 65, Verdict.Go)]
    [InlineData(Activity.Hiking, 66, Verdict.Caution)]
    [InlineData(Activity.Hiking, 85, Verdict.Caution)]
    [InlineData(Activity.Hiking, 86, Verdict.NoGo)]
    [InlineData(Activity.Fishing, 95, Verdict.Go)]
    [InlineData(Activity.Running, 95, Verdict.Go)]
    public void FireRiskThresholds_InclusiveOnlyForCampingAndHiking(Activity activity, int fireRisk, Verdict expected)
    {
        var spot = activity == Activity.Fishing ? CoastalSpot : MountainSpot;
        var report = VerdictEngine.Evaluate(activity, spot, CalmSnapshot(spot.Id, fireRiskIndex: fireRisk), BaseDeparture, BaseNow);

        Assert.Equal(expected, report.Verdict);
    }

    [Theory]
    [InlineData(Activity.Fishing, -5.0, Verdict.Go)]
    [InlineData(Activity.Fishing, -5.1, Verdict.Caution)]
    [InlineData(Activity.Fishing, -10.0, Verdict.Caution)]
    [InlineData(Activity.Fishing, -10.1, Verdict.NoGo)]
    [InlineData(Activity.Fishing, 33.0, Verdict.Go)]
    [InlineData(Activity.Fishing, 33.1, Verdict.Caution)]
    [InlineData(Activity.Fishing, 35.0, Verdict.Caution)]
    [InlineData(Activity.Fishing, 35.1, Verdict.NoGo)]
    [InlineData(Activity.Camping, -5.0, Verdict.Go)]
    [InlineData(Activity.Camping, -5.1, Verdict.Caution)]
    [InlineData(Activity.Camping, -12.0, Verdict.Caution)]
    [InlineData(Activity.Camping, -12.1, Verdict.NoGo)]
    [InlineData(Activity.Camping, 36.0, Verdict.Go)]
    [InlineData(Activity.Hiking, -10.0, Verdict.Go)]
    [InlineData(Activity.Hiking, -10.1, Verdict.Caution)]
    [InlineData(Activity.Hiking, -15.0, Verdict.Caution)]
    [InlineData(Activity.Hiking, -15.1, Verdict.NoGo)]
    [InlineData(Activity.Hiking, 31.0, Verdict.Go)]
    [InlineData(Activity.Hiking, 31.1, Verdict.Caution)]
    [InlineData(Activity.Hiking, 34.0, Verdict.Caution)]
    [InlineData(Activity.Hiking, 34.1, Verdict.NoGo)]
    [InlineData(Activity.Running, -5.0, Verdict.Go)]
    [InlineData(Activity.Running, -5.1, Verdict.Caution)]
    [InlineData(Activity.Running, -10.0, Verdict.Caution)]
    [InlineData(Activity.Running, -10.1, Verdict.NoGo)]
    [InlineData(Activity.Running, 28.0, Verdict.Go)]
    [InlineData(Activity.Running, 28.1, Verdict.Caution)]
    [InlineData(Activity.Running, 32.0, Verdict.Caution)]
    [InlineData(Activity.Running, 32.1, Verdict.NoGo)]
    public void TemperatureThresholds_EvaluatedAtExactBoundaries(Activity activity, double tempC, Verdict expected)
    {
        var spot = activity == Activity.Fishing ? CoastalSpot : MountainSpot;
        var report = VerdictEngine.Evaluate(activity, spot, CalmSnapshot(spot.Id, tempC: tempC), BaseDeparture, BaseNow);

        Assert.Equal(expected, report.Verdict);
    }

    [Theory]
    [InlineData(180, Verdict.Go)]
    [InlineData(179, Verdict.Caution)]
    [InlineData(90, Verdict.Caution)]
    [InlineData(89, Verdict.NoGo)]
    [InlineData(-10, Verdict.NoGo)]
    public void DaylightThresholds_ApplyOnlyToHiking(int minutesUntilSunset, Verdict expected)
    {
        var sunset = BaseDeparture.AddMinutes(minutesUntilSunset);
        var hikingReport = VerdictEngine.Evaluate(Activity.Hiking, MountainSpot, CalmSnapshot(MountainSpot.Id, sunset: sunset), BaseDeparture, BaseNow);
        var runningReport = VerdictEngine.Evaluate(Activity.Running, UrbanSpot, CalmSnapshot(UrbanSpot.Id, sunset: sunset), BaseDeparture, BaseNow);

        Assert.Equal(expected, hikingReport.Verdict);
        Assert.Equal(Verdict.Go, runningReport.Verdict);
    }

    [Theory]
    [InlineData(Activity.Fishing)]
    [InlineData(Activity.Camping)]
    [InlineData(Activity.Hiking)]
    [InlineData(Activity.Running)]
    public void WeatherWarning_AlwaysTriggersImmediateNoGo(Activity activity)
    {
        var spot = activity == Activity.Fishing ? CoastalSpot : MountainSpot;
        var report = VerdictEngine.Evaluate(activity, spot, CalmSnapshot(spot.Id, weatherWarning: true), BaseDeparture, BaseNow);

        Assert.Equal(Verdict.NoGo, report.Verdict);
        Assert.Equal(Metric.Warning, report.TopFactors[0].Metric);
    }

    [Fact]
    public void StaleSnapshot_CapsGoToCaution_AndPreservesCautionOrNoGo()
    {
        var staleTime = BaseNow.AddHours(-3).AddMinutes(-1);

        var goCapped = VerdictEngine.Evaluate(Activity.Running, UrbanSpot, CalmSnapshot(UrbanSpot.Id, fetchedAt: staleTime), BaseDeparture, BaseNow);
        Assert.Equal(Verdict.Caution, goCapped.Verdict);
        Assert.Equal(Freshness.Stale, goCapped.Freshness);
        Assert.Contains(goCapped.TopFactors, f => f.Metric == Metric.DataDelay && f.MessageKo.Contains("갱신 지연"));

        var noGoKept = VerdictEngine.Evaluate(Activity.Running, UrbanSpot, CalmSnapshot(UrbanSpot.Id, fetchedAt: staleTime, windMs: 14.0), BaseDeparture, BaseNow);
        Assert.Equal(Verdict.NoGo, noGoKept.Verdict);
        Assert.Equal(Freshness.Stale, noGoKept.Freshness);
        Assert.DoesNotContain(noGoKept.TopFactors, f => f.Metric == Metric.DataDelay);
    }

    [Fact]
    public void SnapshotExactlyThreeHoursOld_IsStillFresh()
    {
        var boundaryTime = BaseNow.AddHours(-3);
        var report = VerdictEngine.Evaluate(Activity.Running, UrbanSpot, CalmSnapshot(UrbanSpot.Id, fetchedAt: boundaryTime), BaseDeparture, BaseNow);

        Assert.Equal(Freshness.Fresh, report.Freshness);
        Assert.Equal(Verdict.Go, report.Verdict);
    }

    [Fact]
    public void MissingMetrics_CoreWeatherOrActivePm25_ForcesAtLeastCaution()
    {
        var missingWind = VerdictEngine.Evaluate(Activity.Fishing, CoastalSpot, CalmSnapshot(CoastalSpot.Id, windMs: null), BaseDeparture, BaseNow);
        Assert.Equal(Verdict.Caution, missingWind.Verdict);
        Assert.Contains(Metric.Wind, missingWind.MissingMetrics);

        var missingPm25Running = VerdictEngine.Evaluate(Activity.Running, UrbanSpot, CalmSnapshot(UrbanSpot.Id, pm25: null), BaseDeparture, BaseNow);
        Assert.Equal(Verdict.Caution, missingPm25Running.Verdict);
        Assert.Contains(Metric.Pm25, missingPm25Running.MissingMetrics);

        var missingPm25Fishing = VerdictEngine.Evaluate(Activity.Fishing, CoastalSpot, CalmSnapshot(CoastalSpot.Id, pm25: null), BaseDeparture, BaseNow);
        Assert.Equal(Verdict.Go, missingPm25Fishing.Verdict);
        Assert.Contains(Metric.Pm25, missingPm25Fishing.MissingMetrics);
    }

    [Fact]
    public void TopFactors_OrderedBySeverityThenExceedanceRatio_CappedAtTwo()
    {
        // Wind 15 m/s (>10 by 50%), Precip 12 mm/h (>10 by 20%), Wave 2.4 m (>1.5 by 60%), Pm25 50 (Caution)
        var snapshot = CalmSnapshot(CoastalSpot.Id, windMs: 15.0, precipMmH: 12.0, waveM: 2.4, pm25: 50.0);
        var report = VerdictEngine.Evaluate(Activity.Fishing, CoastalSpot, snapshot, BaseDeparture, BaseNow);

        Assert.Equal(Verdict.NoGo, report.Verdict);
        Assert.Equal(2, report.TopFactors.Count);
        Assert.Equal(Metric.Wave, report.TopFactors[0].Metric);
        Assert.Equal(Metric.Wind, report.TopFactors[1].Metric);
    }

    [Fact]
    public void Preset_RooftopTent_TriggersNoGoAtWindOver7Ms()
    {
        var snapshot = CalmSnapshot(InlandSpot.Id, windMs: 7.1);

        var defaultReport = VerdictEngine.Evaluate(Activity.Camping, InlandSpot, snapshot, BaseDeparture, BaseNow);
        var presetReport = VerdictEngine.Evaluate(Activity.Camping, InlandSpot, snapshot, BaseDeparture, BaseNow, new ThresholdOverride(PresetId: "rooftop-tent"));

        Assert.Equal(Verdict.Caution, defaultReport.Verdict);
        Assert.Equal(Verdict.NoGo, presetReport.Verdict);
    }

    [Fact]
    public void Preset_SeasickBoat_TriggersNoGoAtWaveOver1Point2M()
    {
        var snapshot = CalmSnapshot(CoastalSpot.Id, waveM: 1.25);

        var defaultReport = VerdictEngine.Evaluate(Activity.Fishing, CoastalSpot, snapshot, BaseDeparture, BaseNow);
        var presetReport = VerdictEngine.Evaluate(Activity.Fishing, CoastalSpot, snapshot, BaseDeparture, BaseNow, new ThresholdOverride(PresetId: "seasick-boat"));

        Assert.Equal(Verdict.Caution, defaultReport.Verdict);
        Assert.Equal(Verdict.NoGo, presetReport.Verdict);
    }

    [Fact]
    public void CustomOverride_WindNoGo6Ms_OverridesDefaultAndAutoScalesCaution()
    {
        var custom = new ThresholdOverride(WindNoGoMs: 6.0);

        var noGo = VerdictEngine.Evaluate(Activity.Camping, InlandSpot, CalmSnapshot(InlandSpot.Id, windMs: 6.1), BaseDeparture, BaseNow, custom);
        var caution = VerdictEngine.Evaluate(Activity.Camping, InlandSpot, CalmSnapshot(InlandSpot.Id, windMs: 4.6), BaseDeparture, BaseNow, custom);
        var go = VerdictEngine.Evaluate(Activity.Camping, InlandSpot, CalmSnapshot(InlandSpot.Id, windMs: 4.4), BaseDeparture, BaseNow, custom);

        Assert.Equal(Verdict.NoGo, noGo.Verdict);
        Assert.Equal(Verdict.Caution, caution.Verdict);
        Assert.Equal(Verdict.Go, go.Verdict);
    }

    [Fact]
    public void EstimatedSnapshot_SetsFreshnessEstimated_UnlessStaleTakesPrecedence()
    {
        var estimatedFresh = CalmSnapshot(UrbanSpot.Id) with { IsEstimated = true };
        var reportEstimated = VerdictEngine.Evaluate(Activity.Running, UrbanSpot, estimatedFresh, BaseDeparture, BaseNow);
        Assert.Equal(Freshness.Estimated, reportEstimated.Freshness);
        Assert.Equal(Verdict.Go, reportEstimated.Verdict);

        var estimatedStale = CalmSnapshot(UrbanSpot.Id, fetchedAt: BaseNow.AddHours(-4)) with { IsEstimated = true };
        var reportStale = VerdictEngine.Evaluate(Activity.Running, UrbanSpot, estimatedStale, BaseDeparture, BaseNow);
        Assert.Equal(Freshness.Stale, reportStale.Freshness);
        Assert.Equal(Verdict.Caution, reportStale.Verdict);
    }

    [Fact]
    public void EvaluateMetricLevel_ReflectsThirdExceedingMetricOutsideTopTwo()
    {
        // Wind, Wave, Precip all NoGo -> TopFactors only has top 2, but Precip metric level must still be NoGo
        var snapshot = CalmSnapshot(CoastalSpot.Id, windMs: 15.0, waveM: 2.4, precipMmH: 12.0);
        var level = VerdictEngine.EvaluateMetricLevel(Activity.Fishing, CoastalSpot, snapshot, BaseDeparture, Metric.Precip);

        Assert.Equal(Verdict.NoGo, level);
    }
}
