using System.Collections.Frozen;

namespace OutdoorGoNoGo.App.Domain;

public sealed record ThresholdOverride(
    string? PresetId = null,
    double? WindCautionMs = null,
    double? WindNoGoMs = null,
    double? WaveCautionM = null,
    double? WaveNoGoM = null,
    double? PrecipCautionMmH = null,
    double? PrecipNoGoMmH = null,
    double? Pm25Caution = null,
    double? Pm25NoGo = null,
    double? DaylightCautionHours = null,
    double? DaylightNoGoHours = null);

public sealed record ThresholdPresetInfo(
    string Id,
    string LabelKo,
    string DescriptionKo,
    Activity? TargetActivity,
    ThresholdOverride Overrides);

public static class ThresholdPresets
{
    private static readonly ThresholdPresetInfo[] Presets =
    [
        new("default", "기본 기준", "활동별 표준 안전 임계치", null, new ThresholdOverride()),
        new(
            "rooftop-tent",
            "루프탑 텐트·차박",
            "강풍에 취약한 루프탑 텐트 기준(풍속 5m/s 주의, 7m/s 불가)",
            Activity.Camping,
            new ThresholdOverride(WindCautionMs: 5.0, WindNoGoMs: 7.0)),
        new(
            "seasick-boat",
            "멀미 민감 선상낚시",
            "파고·너울 민감 기준(파고 0.8m 주의, 1.2m 불가 / 풍속 6·8m/s)",
            Activity.Fishing,
            new ThresholdOverride(WindCautionMs: 6.0, WindNoGoMs: 8.0, WaveCautionM: 0.8, WaveNoGoM: 1.2)),
        new(
            "beginner-hiking",
            "초보·가족 등산",
            "보수적 등산 기준(풍속 6·10m/s, 강수 0.5·3mm/h, 일몰 여유 4·2시간)",
            Activity.Hiking,
            new ThresholdOverride(WindCautionMs: 6.0, WindNoGoMs: 10.0, PrecipCautionMmH: 0.5, PrecipNoGoMmH: 3.0, DaylightCautionHours: 4.0, DaylightNoGoHours: 2.0)),
        new(
            "sensitive-running",
            "호흡기 민감 러닝",
            "미세먼지 엄격 기준(PM2.5 15 주의, 35 불가)",
            Activity.Running,
            new ThresholdOverride(Pm25Caution: 15.0, Pm25NoGo: 35.0))
    ];

    public static readonly FrozenDictionary<string, ThresholdPresetInfo> ById =
        Presets.ToFrozenDictionary(static p => p.Id, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<ThresholdPresetInfo> All => Presets;

    public static ThresholdBand? ResolveBand(Activity activity, Metric metric, ThresholdOverride? customOverride)
    {
        if (!Thresholds.Table.TryGetValue((activity, metric), out var baseBand))
        {
            return null;
        }

        if (customOverride is null)
        {
            return baseBand;
        }

        var effective = MergePresetAndCustom(customOverride);
        return metric switch
        {
            Metric.Wind => ApplyHighOverride(baseBand, effective.WindCautionMs, effective.WindNoGoMs),
            Metric.Wave => ApplyHighOverride(baseBand, effective.WaveCautionM, effective.WaveNoGoM),
            Metric.Precip => ApplyHighOverride(baseBand, effective.PrecipCautionMmH, effective.PrecipNoGoMmH),
            Metric.Pm25 => ApplyHighOverride(baseBand, effective.Pm25Caution, effective.Pm25NoGo),
            Metric.Daylight => ApplyLowOverride(baseBand, effective.DaylightCautionHours, effective.DaylightNoGoHours),
            _ => baseBand
        };
    }

    private static ThresholdOverride MergePresetAndCustom(ThresholdOverride custom)
    {
        if (string.IsNullOrWhiteSpace(custom.PresetId) || !ById.TryGetValue(custom.PresetId, out var preset))
        {
            return custom;
        }

        var p = preset.Overrides;
        return new ThresholdOverride(
            PresetId: preset.Id,
            WindCautionMs: custom.WindCautionMs ?? p.WindCautionMs,
            WindNoGoMs: custom.WindNoGoMs ?? p.WindNoGoMs,
            WaveCautionM: custom.WaveCautionM ?? p.WaveCautionM,
            WaveNoGoM: custom.WaveNoGoM ?? p.WaveNoGoM,
            PrecipCautionMmH: custom.PrecipCautionMmH ?? p.PrecipCautionMmH,
            PrecipNoGoMmH: custom.PrecipNoGoMmH ?? p.PrecipNoGoMmH,
            Pm25Caution: custom.Pm25Caution ?? p.Pm25Caution,
            Pm25NoGo: custom.Pm25NoGo ?? p.Pm25NoGo,
            DaylightCautionHours: custom.DaylightCautionHours ?? p.DaylightCautionHours,
            DaylightNoGoHours: custom.DaylightNoGoHours ?? p.DaylightNoGoHours);
    }

    private static ThresholdBand ApplyHighOverride(ThresholdBand baseBand, double? cautionOverride, double? noGoOverride)
    {
        if (cautionOverride is null && noGoOverride is null)
        {
            return baseBand;
        }

        var noGo = noGoOverride ?? baseBand.NoGoHigh;
        var caution = cautionOverride
            ?? (noGoOverride is { } n && baseBand.CautionHigh is { } baseC
                ? Math.Min(baseC, Math.Round(n * 0.75, 2))
                : baseBand.CautionHigh);

        return baseBand with { CautionHigh = caution, NoGoHigh = noGo };
    }

    private static ThresholdBand ApplyLowOverride(ThresholdBand baseBand, double? cautionOverride, double? noGoOverride)
    {
        if (cautionOverride is null && noGoOverride is null)
        {
            return baseBand;
        }

        return baseBand with
        {
            CautionLow = cautionOverride ?? baseBand.CautionLow,
            NoGoLow = noGoOverride ?? baseBand.NoGoLow
        };
    }
}
