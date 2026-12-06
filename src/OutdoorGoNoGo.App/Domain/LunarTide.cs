namespace OutdoorGoNoGo.App.Domain;

public sealed record TideInfo(
    int WaterNumber,
    string TideLabelKo,
    string PhaseLabelKo,
    string FlowStrengthKo,
    double MoonAgeDays,
    string TipKo);

/// <summary>
/// 삭망월(29.530588853일) 천문 수식 기반 한국 낚시 표준 물때(8물 기준) 로컬 계산기 (외부 API 호출 0건).
/// </summary>
public static class LunarTide
{
    private const double SynodicMonthDays = 29.530588853;
    private static readonly DateTimeOffset ReferenceNewMoonUtc = new(2000, 1, 6, 18, 14, 0, TimeSpan.Zero);

    public static TideInfo GetTideInfo(DateOnly dateKst)
    {
        // 해당 날짜 정오 KST (= 03:00 UTC) 기준 달의 일령 계산
        var noonUtc = new DateTimeOffset(dateKst.Year, dateKst.Month, dateKst.Day, 3, 0, 0, TimeSpan.Zero);
        var elapsedDays = (noonUtc - ReferenceNewMoonUtc).TotalDays;
        var moonAge = ((elapsedDays % SynodicMonthDays) + SynodicMonthDays) % SynodicMonthDays;

        // 음력 일자 근사 (1..30)
        var lunarDay = (int)Math.Floor(moonAge) + 1;
        if (lunarDay > 30)
        {
            lunarDay = 30;
        }

        // 반달 주기(1..15)로 정규화 후 한국 표준 8물식 물때 매핑 (음력 7일=조금, 8일=무시, 9일=1물 ... 15일=7물 사리)
        var halfCycle = ((lunarDay - 1) % 15) + 1;
        var (waterNum, label, strength, tip) = halfCycle switch
        {
            1 => (8, "8물 (사리)", "강함", "조류가 매우 강해 무거운 봉돌과 밑걸림 대비가 필요합니다"),
            2 => (9, "9물", "강함", "조류 흐름이 활발해 원투·선상 조과가 좋은 시기입니다"),
            3 => (10, "10물", "보통", "조류가 점차 완만해지며 안정적인 채비 운용이 가능합니다"),
            4 => (11, "11물", "보통", "초보자도 찌낚시·생활낚시를 즐기기 좋은 물때입니다"),
            5 => (12, "12물", "약함", "물 흐름이 약해져 방파제·내만권 낚시에 유리합니다"),
            6 => (13, "13물", "약함", "조류가 느려 밑밥 집어 효과가 오래 유지됩니다"),
            7 => (0, "조금", "매우 약함", "조수간만 차가 가장 작은 시기로 선상·갯바위 안전성이 높습니다"),
            8 => (0, "무시", "매우 약함", "조류가 거의 멈추는 시기로 초보 출조와 가족 낚시에 적합합니다"),
            9 => (1, "1물", "약함", "조류가 다시 살아나기 시작하며 물색이 맑은 편입니다"),
            10 => (2, "2물", "약함", "가벼운 채비로 루어·찌낚시 감도를 높이기 좋습니다"),
            11 => (3, "3물", "보통", "조류가 적당히 흘러 어종 활성도가 오르는 구간입니다"),
            12 => (4, "4물", "보통", "전 어종 공략에 균형 잡힌 황금 물때 구간입니다"),
            13 => (5, "5물", "보통", "물 흐름이 힘차져 갯바위·방파제 회유어 진입이 활발합니다"),
            14 => (6, "6물", "강함", "사리 직전으로 조차가 커지므로 간조·만조 시간을 확인하세요"),
            _ => (7, "7물 (사리)", "강함", "조차와 조류가 최고조에 달해 갯바위 고립에 각별히 주의하세요")
        };

        var phase = moonAge switch
        {
            < 1.8 or >= 27.7 => "삭 (그믐)",
            < 6.4 => "초승달",
            < 8.9 => "상현달",
            < 13.5 => "차오르는 달",
            < 16.3 => "보름달",
            < 20.9 => "기우는 달",
            < 23.4 => "하현달",
            _ => "그믐달"
        };

        return new TideInfo(waterNum, label, phase, strength, Math.Round(moonAge, 1), tip);
    }
}
