using System.Globalization;

namespace OutdoorGoNoGo.App.Domain;

public static class VerdictEngine
{
    private static readonly TimeSpan StaleThreshold = TimeSpan.FromHours(3);

    private readonly record struct ScoredFactor(LimitingFactor Factor, double Exceedance);

    public static VerdictReport Evaluate(
        Activity activity,
        Spot spot,
        ConditionSnapshot snapshot,
        DateTimeOffset departure,
        DateTimeOffset now,
        ThresholdOverride? customOverride = null)
    {
        var freshness = now - snapshot.FetchedAt > StaleThreshold
            ? Freshness.Stale
            : snapshot.IsEstimated
                ? Freshness.Estimated
                : Freshness.Fresh;

        List<ScoredFactor> factors = [];
        List<Metric> missing = [];

        if (snapshot.WeatherWarning)
        {
            factors.Add(new ScoredFactor(
                new LimitingFactor(Metric.Warning, Verdict.NoGo, null, "기상특보 발효 중으로 출발이 불가합니다"),
                double.MaxValue));
        }

        EvaluateCoreMetric(activity, Metric.Wind, snapshot.WindMs, "풍속", "m/s", customOverride, factors, missing);
        EvaluateCoreMetric(activity, Metric.Precip, snapshot.PrecipMmH, "강수량", "mm/h", customOverride, factors, missing);
        EvaluateCoreMetric(activity, Metric.Temperature, snapshot.TempC, "기온", "℃", customOverride, factors, missing);

        EvaluatePm25(activity, snapshot.Pm25, customOverride, factors, missing);

        if (activity == Activity.Fishing && spot.Terrain == Terrain.Coastal)
        {
            EvaluateOptionalMetric(activity, Metric.Wave, snapshot.WaveM, "파고", "m", customOverride, factors, missing);
        }

        if (activity is Activity.Camping or Activity.Hiking)
        {
            EvaluateOptionalMetric(activity, Metric.FireRisk, snapshot.FireRiskIndex, "산불위험지수", "점", customOverride, factors, missing);
        }

        if (activity == Activity.Hiking)
        {
            EvaluateDaylight(snapshot.Sunset, departure, customOverride, factors, missing);
        }

        var verdict = Verdict.Go;
        foreach (var item in factors)
        {
            if (item.Factor.Level > verdict)
            {
                verdict = item.Factor.Level;
            }
        }

        if (freshness == Freshness.Stale && verdict == Verdict.Go)
        {
            verdict = Verdict.Caution;
            factors.Add(new ScoredFactor(
                new LimitingFactor(Metric.DataDelay, Verdict.Caution, null, "기상 데이터 갱신 지연, 출발 전 현장 확인 필요"),
                0.0));
        }

        factors.Sort(static (a, b) =>
        {
            var levelCmp = ((int)b.Factor.Level).CompareTo((int)a.Factor.Level);
            if (levelCmp != 0)
            {
                return levelCmp;
            }

            var exceedanceCmp = b.Exceedance.CompareTo(a.Exceedance);
            return exceedanceCmp != 0
                ? exceedanceCmp
                : ((int)a.Factor.Metric).CompareTo((int)b.Factor.Metric);
        });

        var topCount = Math.Min(2, factors.Count);
        var topFactors = new LimitingFactor[topCount];
        for (var i = 0; i < topCount; i++)
        {
            topFactors[i] = factors[i].Factor;
        }

        return new VerdictReport(verdict, topFactors, freshness, missing);
    }

    public static Verdict EvaluateMetricLevel(
        Activity activity,
        Spot spot,
        ConditionSnapshot snapshot,
        DateTimeOffset departure,
        Metric metric,
        ThresholdOverride? customOverride = null)
    {
        List<ScoredFactor> factors = [];
        List<Metric> missing = [];

        switch (metric)
        {
            case Metric.Warning:
                return snapshot.WeatherWarning ? Verdict.NoGo : Verdict.Go;
            case Metric.Wind:
                EvaluateCoreMetric(activity, Metric.Wind, snapshot.WindMs, "풍속", "m/s", customOverride, factors, missing);
                break;
            case Metric.Precip:
                EvaluateCoreMetric(activity, Metric.Precip, snapshot.PrecipMmH, "강수량", "mm/h", customOverride, factors, missing);
                break;
            case Metric.Temperature:
                EvaluateCoreMetric(activity, Metric.Temperature, snapshot.TempC, "기온", "℃", customOverride, factors, missing);
                break;
            case Metric.Pm25:
                EvaluatePm25(activity, snapshot.Pm25, customOverride, factors, missing);
                break;
            case Metric.Wave when activity == Activity.Fishing && spot.Terrain == Terrain.Coastal:
                EvaluateOptionalMetric(activity, Metric.Wave, snapshot.WaveM, "파고", "m", customOverride, factors, missing);
                break;
            case Metric.FireRisk when activity is Activity.Camping or Activity.Hiking:
                EvaluateOptionalMetric(activity, Metric.FireRisk, snapshot.FireRiskIndex, "산불위험지수", "점", customOverride, factors, missing);
                break;
            case Metric.Daylight when activity == Activity.Hiking:
                EvaluateDaylight(snapshot.Sunset, departure, customOverride, factors, missing);
                break;
        }

        return factors.Count > 0 ? factors[0].Factor.Level : Verdict.Go;
    }

    private static void EvaluateCoreMetric(
        Activity activity,
        Metric metric,
        double? value,
        string labelKo,
        string unit,
        ThresholdOverride? customOverride,
        List<ScoredFactor> factors,
        List<Metric> missing)
    {
        if (value is null)
        {
            missing.Add(metric);
            factors.Add(new ScoredFactor(
                new LimitingFactor(metric, Verdict.Caution, null, $"{labelKo} 핵심 기상 결측으로 현장 확인이 필요합니다"),
                0.0));
            return;
        }

        EvaluateBand(activity, metric, value.Value, labelKo, unit, customOverride, factors);
    }

    private static void EvaluatePm25(
        Activity activity,
        double? value,
        ThresholdOverride? customOverride,
        List<ScoredFactor> factors,
        List<Metric> missing)
    {
        if (value is null)
        {
            missing.Add(Metric.Pm25);
            if (activity is Activity.Running or Activity.Hiking)
            {
                factors.Add(new ScoredFactor(
                    new LimitingFactor(Metric.Pm25, Verdict.Caution, null, "초미세먼지 정보 결측으로 주의가 필요합니다"),
                    0.0));
            }

            return;
        }

        EvaluateBand(activity, Metric.Pm25, value.Value, "초미세먼지", "㎍/㎥", customOverride, factors);
    }

    private static void EvaluateOptionalMetric(
        Activity activity,
        Metric metric,
        double? value,
        string labelKo,
        string unit,
        ThresholdOverride? customOverride,
        List<ScoredFactor> factors,
        List<Metric> missing)
    {
        if (value is null)
        {
            missing.Add(metric);
            return;
        }

        EvaluateBand(activity, metric, value.Value, labelKo, unit, customOverride, factors);
    }

    private static void EvaluateDaylight(
        DateTimeOffset? sunset,
        DateTimeOffset departure,
        ThresholdOverride? customOverride,
        List<ScoredFactor> factors,
        List<Metric> missing)
    {
        if (sunset is null)
        {
            missing.Add(Metric.Daylight);
            return;
        }

        var band = ThresholdPresets.ResolveBand(Activity.Hiking, Metric.Daylight, customOverride);
        if (band is null)
        {
            return;
        }

        var remainingHours = (sunset.Value - departure).TotalHours;

        if (band.NoGoLow is { } noGoLow && remainingHours < noGoLow)
        {
            var exceedance = (noGoLow - remainingHours) / noGoLow;
            var message = remainingHours <= 0
                ? "일몰 이후 시간대라 산행이 불가합니다"
                : string.Create(CultureInfo.InvariantCulture, $"일몰까지 {remainingHours:0.0}시간 남아 하산 여유가 부족합니다");
            factors.Add(new ScoredFactor(
                new LimitingFactor(Metric.Daylight, Verdict.NoGo, remainingHours, message),
                exceedance));
            return;
        }

        if (band.CautionLow is not { } cautionLow || !(remainingHours < cautionLow))
        {
            return;
        }

        var cautionExceedance = (cautionLow - remainingHours) / cautionLow;
        var cautionMessage = string.Create(CultureInfo.InvariantCulture, $"일몰까지 {remainingHours:0.0}시간 남아 빠른 하산이 필요합니다");
        factors.Add(new ScoredFactor(
            new LimitingFactor(Metric.Daylight, Verdict.Caution, remainingHours, cautionMessage),
            cautionExceedance));
    }

    private static void EvaluateBand(
        Activity activity,
        Metric metric,
        double value,
        string labelKo,
        string unit,
        ThresholdOverride? customOverride,
        List<ScoredFactor> factors)
    {
        var band = ThresholdPresets.ResolveBand(activity, metric, customOverride);
        if (band is null)
        {
            return;
        }

        if (band.NoGoHigh is { } noGoHigh && ExceedsHigh(value, noGoHigh, band.InclusiveHigh))
        {
            var exceedance = ComputeHighExceedance(value, noGoHigh);
            factors.Add(new ScoredFactor(
                new LimitingFactor(metric, Verdict.NoGo, value, FormatHighMessage(labelKo, value, unit, Verdict.NoGo)),
                exceedance));
            return;
        }

        if (band.NoGoLow is { } noGoLow && value < noGoLow)
        {
            var exceedance = ComputeLowExceedance(value, noGoLow);
            factors.Add(new ScoredFactor(
                new LimitingFactor(metric, Verdict.NoGo, value, FormatLowMessage(labelKo, value, unit, Verdict.NoGo)),
                exceedance));
            return;
        }

        if (band.CautionHigh is { } cautionHigh && ExceedsHigh(value, cautionHigh, band.InclusiveHigh))
        {
            var exceedance = ComputeHighExceedance(value, cautionHigh);
            factors.Add(new ScoredFactor(
                new LimitingFactor(metric, Verdict.Caution, value, FormatHighMessage(labelKo, value, unit, Verdict.Caution)),
                exceedance));
            return;
        }

        if (band.CautionLow is not { } cautionLow || !(value < cautionLow))
        {
            return;
        }

        var lowExceedance = ComputeLowExceedance(value, cautionLow);
        factors.Add(new ScoredFactor(
            new LimitingFactor(metric, Verdict.Caution, value, FormatLowMessage(labelKo, value, unit, Verdict.Caution)),
            lowExceedance));
    }

    private static bool ExceedsHigh(double value, double limit, bool inclusive) =>
        inclusive ? value >= limit : value > limit;

    private static double ComputeHighExceedance(double value, double limit) =>
        (value - limit) / Math.Max(Math.Abs(limit), 1.0);

    private static double ComputeLowExceedance(double value, double limit) =>
        (limit - value) / Math.Max(Math.Abs(limit), 1.0);

    private static string FormatHighMessage(string labelKo, double value, string unit, Verdict level)
    {
        var severity = level == Verdict.NoGo ? "위험 수준입니다" : "주의가 필요합니다";
        return string.Create(CultureInfo.InvariantCulture, $"{labelKo} {value:0.#}{unit}로 {severity}");
    }

    private static string FormatLowMessage(string labelKo, double value, string unit, Verdict level)
    {
        var severity = level == Verdict.NoGo ? "저체온 위험 수준입니다" : "보온 주의가 필요합니다";
        return string.Create(CultureInfo.InvariantCulture, $"{labelKo} {value:0.#}{unit}로 {severity}");
    }
}
