namespace OutdoorGoNoGo.App.Domain;

public static class Labels
{
    public static readonly Activity[] AllActivities =
    [
        Activity.Fishing,
        Activity.Camping,
        Activity.Hiking,
        Activity.Running
    ];

    public static bool TryParseActivity(string? slug, out Activity activity)
    {
        if (string.Equals(slug, "fishing", StringComparison.OrdinalIgnoreCase))
        {
            activity = Activity.Fishing;
            return true;
        }

        if (string.Equals(slug, "camping", StringComparison.OrdinalIgnoreCase))
        {
            activity = Activity.Camping;
            return true;
        }

        if (string.Equals(slug, "hiking", StringComparison.OrdinalIgnoreCase))
        {
            activity = Activity.Hiking;
            return true;
        }

        if (string.Equals(slug, "running", StringComparison.OrdinalIgnoreCase))
        {
            activity = Activity.Running;
            return true;
        }

        activity = default;
        return false;
    }

    public static string ToActivitySlug(Activity activity) => activity switch
    {
        Activity.Fishing => "fishing",
        Activity.Camping => "camping",
        Activity.Hiking => "hiking",
        Activity.Running => "running",
        _ => "hiking"
    };

    public static string ToActivityLabelKo(Activity activity) => activity switch
    {
        Activity.Fishing => "낚시",
        Activity.Camping => "캠핑",
        Activity.Hiking => "등산",
        Activity.Running => "러닝",
        _ => "등산"
    };

    public static string ToTerrainLabelKo(Terrain terrain) => terrain switch
    {
        Terrain.Coastal => "해안",
        Terrain.Inland => "내륙",
        Terrain.Mountain => "산악",
        Terrain.Urban => "도심",
        _ => "기타"
    };

    public static string ToVerdictSlug(Verdict verdict) => verdict switch
    {
        Verdict.Go => "go",
        Verdict.Caution => "caution",
        Verdict.NoGo => "nogo",
        _ => "caution"
    };

    public static string ToVerdictDisplay(Verdict verdict) => verdict switch
    {
        Verdict.Go => "GO",
        Verdict.Caution => "CAUTION",
        Verdict.NoGo => "NO-GO",
        _ => "CAUTION"
    };

    public static string ToVerdictSummaryKo(Verdict verdict) => verdict switch
    {
        Verdict.Go => "출발하기 좋은 조건입니다",
        Verdict.Caution => "주의 요소를 확인하고 출발하세요",
        Verdict.NoGo => "출발을 미루는 것을 권장합니다",
        _ => "현장 기상을 확인하세요"
    };

    public static string ToMetricLabelKo(Metric metric) => metric switch
    {
        Metric.Wind => "풍속",
        Metric.Wave => "파고",
        Metric.Precip => "강수량",
        Metric.Pm25 => "초미세먼지",
        Metric.FireRisk => "산불위험지수",
        Metric.Temperature => "기온",
        Metric.Daylight => "일몰 여유",
        Metric.Warning => "기상특보",
        Metric.DataDelay => "데이터 지연",
        _ => "지표"
    };
}
