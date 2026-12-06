using System.Globalization;

namespace OutdoorGoNoGo.App.Domain;

public sealed record HourlyVerdictPoint(
    DateTimeOffset TimeKst,
    Verdict Verdict,
    double? WindMs,
    double? TempC,
    double? PrecipMmH,
    double? WaveM,
    double? Pm25);

public sealed record GoldenWindow(
    DateTimeOffset StartKst,
    DateTimeOffset EndKst,
    int DurationHours,
    Verdict Level,
    string SummaryKo);

public sealed record ActivityBriefing(
    string HeadlineKo,
    string PrimaryMetricLabel,
    string PrimaryMetricValue,
    string SecondaryMetricLabel,
    string SecondaryMetricValue,
    string GearTipKo,
    TideInfo? Tide = null,
    DateTimeOffset? SunriseKst = null,
    DateTimeOffset? SunsetKst = null,
    DateTimeOffset? DescentDeadlineKst = null,
    double? DaylightProgressPct = null);

public sealed record TimelineSummary(
    IReadOnlyList<HourlyVerdictPoint> Points,
    GoldenWindow? BestWindow,
    ActivityBriefing Briefing);

public static class TimelineAnalyzer
{
    private static readonly TimeSpan KstOffset = TimeSpan.FromHours(9);

    public static TimelineSummary Analyze(
        Activity activity,
        Spot spot,
        IReadOnlyList<ConditionSnapshot> snapshots,
        DateTimeOffset departureKst,
        DateTimeOffset nowUtc,
        ThresholdOverride? customOverride = null)
    {
        List<HourlyVerdictPoint> points = new(snapshots.Count);

        foreach (var snap in snapshots)
        {
            var timeKst = snap.TargetTime.ToOffset(KstOffset);
            var (_, sunsetKst) = SunCalc.GetSunTimesKst(spot.Lat, spot.Lon, DateOnly.FromDateTime(timeKst.Date));
            var evalSnap = snap with { Sunset = sunsetKst };
            var report = VerdictEngine.Evaluate(activity, spot, evalSnap, timeKst, nowUtc, customOverride);
            points.Add(new HourlyVerdictPoint(
                timeKst,
                report.Verdict,
                snap.WindMs,
                snap.TempC,
                snap.PrecipMmH,
                spot.Terrain == Terrain.Coastal ? snap.WaveM : null,
                snap.Pm25));
        }

        var bestWindow = FindBestWindow(points, Verdict.Go) ?? FindBestWindow(points, Verdict.Caution);
        var briefing = BuildBriefing(activity, spot, points, departureKst);

        return new TimelineSummary(points, bestWindow, briefing);
    }

    private static GoldenWindow? FindBestWindow(List<HourlyVerdictPoint> points, Verdict targetLevel)
    {
        if (points.Count == 0)
        {
            return null;
        }

        var bestStart = -1;
        var bestLen = 0;

        var curStart = -1;
        var curLen = 0;

        for (var i = 0; i < points.Count; i++)
        {
            var qualifies = points[i].Verdict <= targetLevel;
            if (qualifies)
            {
                if (curStart < 0)
                {
                    curStart = i;
                }

                curLen++;
                if (curLen > bestLen)
                {
                    bestLen = curLen;
                    bestStart = curStart;
                }
            }
            else
            {
                curStart = -1;
                curLen = 0;
            }
        }

        if (bestStart < 0 || bestLen == 0)
        {
            return null;
        }

        var startTime = points[bestStart].TimeKst;
        var endTime = points[bestStart + bestLen - 1].TimeKst.AddHours(1);
        var prefix = targetLevel == Verdict.Go ? "최적 출발 골든타임" : "상대적 양호 구간(주의)";
        var endLabel = endTime.Date != startTime.Date
            ? endTime.ToString("MM/dd HH:mm", CultureInfo.InvariantCulture)
            : endTime.ToString("HH:mm", CultureInfo.InvariantCulture);
        var summary = string.Create(
            CultureInfo.InvariantCulture,
            $"{prefix}: {startTime:MM/dd HH:mm} ~ {endLabel} ({bestLen}시간 연속)");

        return new GoldenWindow(startTime, endTime, bestLen, targetLevel, summary);
    }

    private static ActivityBriefing BuildBriefing(
        Activity activity,
        Spot spot,
        List<HourlyVerdictPoint> points,
        DateTimeOffset departureKst)
    {
        var window24 = points.Take(24).ToList();
        var (sunrise, sunset) = SunCalc.GetSunTimesKst(spot.Lat, spot.Lon, DateOnly.FromDateTime(departureKst.Date));

        return activity switch
        {
            Activity.Fishing => BuildFishingBriefing(spot, window24, departureKst),
            Activity.Camping => BuildCampingBriefing(window24),
            Activity.Hiking => BuildHikingBriefing(window24, departureKst, sunrise, sunset),
            _ => BuildRunningBriefing(window24)
        };
    }

    private static ActivityBriefing BuildFishingBriefing(
        Spot spot,
        List<HourlyVerdictPoint> window24,
        DateTimeOffset departureKst)
    {
        var tide = LunarTide.GetTideInfo(DateOnly.FromDateTime(departureKst.Date));
        var maxWind = window24.Where(static p => p.WindMs.HasValue).Select(static p => p.WindMs!.Value).DefaultIfEmpty(0).Max();
        var maxWave = spot.Terrain == Terrain.Coastal
            ? window24.Where(static p => p.WaveM.HasValue).Select(static p => p.WaveM!.Value).DefaultIfEmpty(0).Max()
            : (double?)null;

        var secLabel = maxWave.HasValue ? "24h 최대 파고" : "24h 최대 풍속";
        var secVal = maxWave.HasValue
            ? string.Create(CultureInfo.InvariantCulture, $"{maxWave.Value:0.0}m")
            : string.Create(CultureInfo.InvariantCulture, $"{maxWind:0.0}m/s");

        return new ActivityBriefing(
            "낚시 물때 및 해상 브리핑",
            "오늘 물때",
            $"{tide.TideLabelKo} · 조류 {tide.FlowStrengthKo}",
            secLabel,
            secVal,
            tide.TipKo,
            Tide: tide);
    }

    private static ActivityBriefing BuildCampingBriefing(List<HourlyVerdictPoint> window24)
    {
        var nightPoints = window24.Where(static p => p.TimeKst.Hour is >= 21 or <= 7).ToList();
        var tempSource = nightPoints.Count > 0 ? nightPoints : window24;
        var minNightTemp = tempSource.Where(static p => p.TempC.HasValue).Select(static p => p.TempC!.Value).DefaultIfEmpty(10.0).Min();
        var maxWind = window24.Where(static p => p.WindMs.HasValue).Select(static p => p.WindMs!.Value).DefaultIfEmpty(0.0).Max();

        var gearTip = minNightTemp switch
        {
            <= -10.0 => "극동계 침낭(내한 -15℃ 이하)과 난방기구·일산화탄소 경보기가 필수입니다",
            <= 0.0 => "동계 침낭(내한 -5℃ 이하)과 바닥 단열 매트, 핫팩을 준비하세요",
            <= 12.0 => "3계절 침낭과 야간 방풍 경량 패딩으로 일교차에 대비하세요",
            _ => "하계 침낭이나 얇은 이불과 통풍용 타프 조합이 쾌적합니다"
        };

        if (maxWind > 7.0)
        {
            gearTip += " (야간 돌풍 대비 팩다운·스트링 보강 권장)";
        }

        return new ActivityBriefing(
            "캠핑 야간 최저기온 및 침낭 브리핑",
            "야간 최저기온",
            string.Create(CultureInfo.InvariantCulture, $"{minNightTemp:0.#}℃"),
            "24h 최대 풍속",
            string.Create(CultureInfo.InvariantCulture, $"{maxWind:0.0}m/s"),
            gearTip);
    }

    private static ActivityBriefing BuildHikingBriefing(
        List<HourlyVerdictPoint> window24,
        DateTimeOffset departureKst,
        DateTimeOffset sunrise,
        DateTimeOffset sunset)
    {
        var deadline = sunset.AddMinutes(-90);
        var totalDayMinutes = Math.Max(1.0, (sunset - sunrise).TotalMinutes);
        var elapsed = (departureKst - sunrise).TotalMinutes;
        var progress = Math.Clamp(elapsed / totalDayMinutes * 100.0, 0.0, 100.0);

        var minTemp = window24.Where(static p => p.TempC.HasValue).Select(static p => p.TempC!.Value).DefaultIfEmpty(12.0).Min();
        var gearTip = minTemp switch
        {
            <= -5.0 => "정상부 결빙 대비 아이젠·스패츠와 방풍 하드쉘을 반드시 챙기세요",
            <= 5.0 => "능선 체감온도가 낮으므로 플리스·경량 패딩 레이어링과 장갑을 권장합니다",
            <= 20.0 => "땀 배출이 빠른 베이스레이어와 얇은 바람막이 조합이 적합합니다",
            _ => "모자·선크림과 충분한 식수(1.5L 이상)를 준비해 탈수를 예방하세요"
        };

        return new ActivityBriefing(
            "등산 일조 및 하산 마감 브리핑",
            "권장 하산 마감",
            deadline.ToString("HH:mm", CultureInfo.InvariantCulture),
            "일출 / 일몰",
            $"{sunrise.ToString("HH:mm", CultureInfo.InvariantCulture)} / {sunset.ToString("HH:mm", CultureInfo.InvariantCulture)}",
            gearTip,
            SunriseKst: sunrise,
            SunsetKst: sunset,
            DescentDeadlineKst: deadline,
            DaylightProgressPct: Math.Round(progress, 1));
    }

    private static ActivityBriefing BuildRunningBriefing(List<HourlyVerdictPoint> window24)
    {
        var bestSlot = window24
            .OrderBy(static p => (int)p.Verdict)
            .ThenBy(static p => p.Pm25 ?? 30.0)
            .ThenBy(static p => Math.Abs((p.TempC ?? 15.0) - 14.0))
            .FirstOrDefault();

        var bestLabel = bestSlot is not null
            ? bestSlot.TimeKst.ToString("MM/dd HH:mm", CultureInfo.InvariantCulture)
            : "정보 수집 중";

        var bestPm = bestSlot?.Pm25 is { } pm
            ? string.Create(CultureInfo.InvariantCulture, $"PM2.5 {pm:0}㎍/㎥")
            : "대기질 양호";

        var temp = bestSlot?.TempC ?? 15.0;
        var tip = temp switch
        {
            <= 0.0 => "빙판 미끄럼 주의, 넥워머·장갑과 충분한 워밍업이 필요합니다",
            <= 10.0 => "초반 체온 유지를 위해 긴팔 기능성 티셔츠와 얇은 윈드브레이커를 추천합니다",
            <= 22.0 => "기록 단축에 가장 쾌적한 기온대입니다. 가벼운 싱글렛·반팔을 권장합니다",
            _ => "온열 스트레스 구간입니다. 20분마다 수분·전해질을 보충하고 페이스를 낮추세요"
        };

        return new ActivityBriefing(
            "러닝 최적 시간대 및 컨디션 브리핑",
            "추천 러닝 시각",
            bestLabel,
            "예상 대기질",
            bestPm,
            tip);
    }
}
