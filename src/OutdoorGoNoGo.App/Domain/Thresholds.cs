using System.Collections.Frozen;

namespace OutdoorGoNoGo.App.Domain;

public sealed record ThresholdBand(
    double? CautionHigh,
    double? NoGoHigh,
    double? CautionLow = null,
    double? NoGoLow = null,
    bool InclusiveHigh = false);

public static class Thresholds
{
    public static readonly FrozenDictionary<(Activity Activity, Metric Metric), ThresholdBand> Table =
        new Dictionary<(Activity, Metric), ThresholdBand>
        {
            // Wind (m/s)
            [(Activity.Fishing, Metric.Wind)] = new(7.0, 10.0),
            [(Activity.Camping, Metric.Wind)] = new(7.0, 10.0),
            [(Activity.Hiking, Metric.Wind)] = new(8.0, 12.0),
            [(Activity.Running, Metric.Wind)] = new(8.0, 12.0),

            // Wave (m) - Coastal Fishing only
            [(Activity.Fishing, Metric.Wave)] = new(1.0, 1.5),

            // Precipitation (mm/h)
            [(Activity.Fishing, Metric.Precip)] = new(2.0, 10.0),
            [(Activity.Camping, Metric.Precip)] = new(3.0, 10.0),
            [(Activity.Hiking, Metric.Precip)] = new(1.0, 5.0),
            [(Activity.Running, Metric.Precip)] = new(1.0, 5.0),

            // PM2.5 (ug/m3)
            [(Activity.Fishing, Metric.Pm25)] = new(35.0, 75.0),
            [(Activity.Camping, Metric.Pm25)] = new(35.0, 75.0),
            [(Activity.Hiking, Metric.Pm25)] = new(35.0, 75.0),
            [(Activity.Running, Metric.Pm25)] = new(25.0, 50.0),

            // FireRisk (0~100, inclusive >=)
            [(Activity.Camping, Metric.FireRisk)] = new(66.0, 86.0, InclusiveHigh: true),
            [(Activity.Hiking, Metric.FireRisk)] = new(66.0, 86.0, InclusiveHigh: true),

            // Temperature (C)
            [(Activity.Fishing, Metric.Temperature)] = new(33.0, 35.0, -5.0, -10.0),
            [(Activity.Camping, Metric.Temperature)] = new(null, null, -5.0, -12.0),
            [(Activity.Hiking, Metric.Temperature)] = new(31.0, 34.0, -10.0, -15.0),
            [(Activity.Running, Metric.Temperature)] = new(28.0, 32.0, -5.0, -10.0),

            // Daylight remaining hours - Hiking only
            [(Activity.Hiking, Metric.Daylight)] = new(null, null, 3.0, 1.5),
        }.ToFrozenDictionary();
}
