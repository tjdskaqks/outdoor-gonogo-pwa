using System.Collections.Frozen;

namespace OutdoorGoNoGo.App.Domain;

public sealed record PointOfInterest(
    string Id,
    string Name,
    string SidoName,
    double Lat,
    double Lon,
    Terrain Terrain,
    Activity PrimaryActivity,
    string SpotId);

/// <summary>
/// 사용자 검색·탐색용 전국 200개 아웃도어 포인트(POI) 마스터.
/// 각 POI는 가장 가까운 수집 거점(60개 SpotCatalog)의 스냅샷을 공유하므로 공공 API 호출량이 늘어나지 않습니다.
/// </summary>
public static class PoiCatalog
{
    private static readonly PointOfInterest[] Pois = BuildCatalog();

    public static readonly FrozenDictionary<string, PointOfInterest> ById =
        Pois.ToFrozenDictionary(static p => p.Id, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<PointOfInterest> All => Pois;

    public static IReadOnlyList<PointOfInterest> Search(string? query, Activity? activity = null, string? sido = null)
    {
        var trimmed = query?.Trim();
        var hasQuery = !string.IsNullOrWhiteSpace(trimmed);
        var hasSido = !string.IsNullOrWhiteSpace(sido);

        List<PointOfInterest> matched = [];
        foreach (var poi in Pois)
        {
            if (hasSido && !string.Equals(poi.SidoName, sido, StringComparison.Ordinal))
            {
                continue;
            }

            if (hasQuery
                && !poi.Name.Contains(trimmed!, StringComparison.OrdinalIgnoreCase)
                && !poi.SidoName.Contains(trimmed!, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (activity is { } act && !hasQuery && poi.PrimaryActivity != act && !IsCompatibleActivity(poi, act))
            {
                continue;
            }

            matched.Add(poi);
        }

        if (activity is { } targetAct)
        {
            matched.Sort((a, b) =>
            {
                var aPrimary = a.PrimaryActivity == targetAct ? 0 : 1;
                var bPrimary = b.PrimaryActivity == targetAct ? 0 : 1;
                var cmp = aPrimary.CompareTo(bPrimary);
                return cmp != 0 ? cmp : string.Compare(a.Name, b.Name, StringComparison.Ordinal);
            });
        }

        return matched;
    }

    public static PointOfInterest Nearest(double lat, double lon, Activity? preferredActivity = null)
    {
        PointOfInterest? best = null;
        var bestDistance = double.MaxValue;

        foreach (var poi in Pois)
        {
            if (preferredActivity is { } act && poi.PrimaryActivity != act && !IsCompatibleActivity(poi, act))
            {
                continue;
            }

            var dist = SpotCatalog.HaversineKm(lat, lon, poi.Lat, poi.Lon);
            if (dist < bestDistance)
            {
                bestDistance = dist;
                best = poi;
            }
        }

        if (best is not null)
        {
            return best;
        }

        var fallbackSpot = SpotCatalog.Nearest(lat, lon);
        return ById[fallbackSpot.Id];
    }

    private static bool IsCompatibleActivity(PointOfInterest poi, Activity activity) => activity switch
    {
        Activity.Fishing => poi.Terrain is Terrain.Coastal or Terrain.Inland,
        Activity.Camping => poi.Terrain is Terrain.Inland or Terrain.Mountain or Terrain.Coastal,
        Activity.Hiking => poi.Terrain == Terrain.Mountain,
        Activity.Running => poi.Terrain is Terrain.Urban or Terrain.Coastal or Terrain.Inland,
        _ => true
    };

    private static string ResolveNearestSpotId(double lat, double lon, Terrain terrain)
    {
        Spot? best = null;
        var bestDist = double.MaxValue;

        foreach (var spot in SpotCatalog.All)
        {
            if (terrain == Terrain.Coastal && spot.Terrain != Terrain.Coastal)
            {
                continue;
            }

            var dist = SpotCatalog.HaversineKm(lat, lon, spot.Lat, spot.Lon);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = spot;
            }
        }

        return (best ?? SpotCatalog.Nearest(lat, lon)).Id;
    }

    private static PointOfInterest Create(
        string id,
        string name,
        string sidoName,
        double lat,
        double lon,
        Terrain terrain,
        Activity primaryActivity) =>
        new(id, name, sidoName, lat, lon, terrain, primaryActivity, ResolveNearestSpotId(lat, lon, terrain));

    private static PointOfInterest[] BuildCatalog()
    {
        List<PointOfInterest> list = new(210);

        // 1. 기존 60개 수집 거점(Spot) 전원 포함 (기존 URL 100% 하위 호환)
        foreach (var spot in SpotCatalog.All)
        {
            var primary = spot.Terrain switch
            {
                Terrain.Coastal => Activity.Fishing,
                Terrain.Mountain => Activity.Hiking,
                Terrain.Urban => Activity.Running,
                _ => Activity.Camping
            };
            list.Add(new PointOfInterest(spot.Id, spot.Name, spot.SidoName, spot.Lat, spot.Lon, spot.Terrain, primary, spot.Id));
        }

        // 2. 전국 주요 낚시 포인트 60곳 (방파제·갯바위·선착장·저수지 — 어신 스타일 확장)
        PointOfInterest[] extraFishing =
        [
            // 서해·인천·경기·충남
            Create("fish-incheon-namhang", "인천 남항 부두 방파제", "인천", 37.4519, 126.6213, Terrain.Coastal, Activity.Fishing),
            Create("fish-incheon-muuido", "무의도 큰무리 선착장", "인천", 37.4038, 126.4188, Terrain.Coastal, Activity.Fishing),
            Create("fish-incheon-sido", "시도 수기해변 갯바위", "인천", 37.5425, 126.4253, Terrain.Coastal, Activity.Fishing),
            Create("fish-incheon-ganghwa-oepo", "강화 외포리 선착장", "인천", 37.7007, 126.3738, Terrain.Coastal, Activity.Fishing),
            Create("fish-siheung-oido", "시흥 오이도 빨간등대 방파제", "경기", 37.3455, 126.6879, Terrain.Coastal, Activity.Fishing),
            Create("fish-ansan-bangameori", "대부도 방아머리 선착장", "경기", 37.2896, 126.5718, Terrain.Coastal, Activity.Fishing),
            Create("fish-ansan-tando", "대부도 탄도항 방파제", "경기", 37.1869, 126.6476, Terrain.Coastal, Activity.Fishing),
            Create("fish-hwaseong-jeongok", "화성 전곡항 방파제", "경기", 37.1852, 126.6525, Terrain.Coastal, Activity.Fishing),
            Create("fish-pyeongtaek-ho", "평택호 아산만 방조제", "경기", 36.9178, 126.9122, Terrain.Inland, Activity.Fishing),
            Create("fish-dangjin-seokmun", "당진 석문방조제", "충남", 37.0558, 126.5494, Terrain.Coastal, Activity.Fishing),
            Create("fish-dangjin-janggohang", "당진 장고항 방파제", "충남", 37.0221, 126.5335, Terrain.Coastal, Activity.Fishing),
            Create("fish-seosan-samgilpo", "서산 삼길포항 좌대·방파제", "충남", 37.0044, 126.4539, Terrain.Coastal, Activity.Fishing),
            Create("fish-taean-sinjindo", "태안 신진도항 방파제", "충남", 36.6838, 126.1355, Terrain.Coastal, Activity.Fishing),
            Create("fish-taean-anmyeon-baeksa", "안면도 백사장항 방파제", "충남", 36.5881, 126.3168, Terrain.Coastal, Activity.Fishing),
            Create("fish-taean-yeongmok", "태안 영목항 선착장", "충남", 36.3951, 126.4281, Terrain.Coastal, Activity.Fishing),
            Create("fish-boryeong-ocheon", "보령 오천항 선상·방파제", "충남", 36.4402, 126.5208, Terrain.Coastal, Activity.Fishing),
            Create("fish-boryeong-muchangpo", "보령 무창포항 방파제", "충남", 36.2464, 126.5356, Terrain.Coastal, Activity.Fishing),
            Create("fish-seocheon-hongwon", "서천 홍원항 방파제", "충남", 36.1566, 126.5015, Terrain.Coastal, Activity.Fishing),
            Create("fish-yesan-yedang", "예산 예당저수지 좌대", "충남", 36.6317, 126.7985, Terrain.Inland, Activity.Fishing),

            // 전북·전남·남해 서부
            Create("fish-gunsan-yami", "군산 야미도 방파제", "전북", 35.8404, 126.4914, Terrain.Coastal, Activity.Fishing),
            Create("fish-gunsan-seonyudo", "군산 선유도 갯바위", "전북", 35.8109, 126.4163, Terrain.Coastal, Activity.Fishing),
            Create("fish-buan-gomso", "부안 곰소항 방파제", "전북", 35.5867, 126.6122, Terrain.Coastal, Activity.Fishing),
            Create("fish-yeosu-gukdong", "여수 국동항 선착장", "전남", 34.7259, 127.7285, Terrain.Coastal, Activity.Fishing),
            Create("fish-yeosu-dolsan", "여수 돌산 군내리 방파제", "전남", 34.6512, 127.7720, Terrain.Coastal, Activity.Fishing),
            Create("fish-yeosu-sora", "여수 소라면 여자만 갯바위", "전남", 34.7903, 127.6147, Terrain.Coastal, Activity.Fishing),
            Create("fish-goheung-nokdong", "고흥 녹동항 방파제", "전남", 34.5279, 127.1436, Terrain.Coastal, Activity.Fishing),
            Create("fish-goheung-narodo", "고흥 나로도 축정항", "전남", 34.4694, 127.4508, Terrain.Coastal, Activity.Fishing),
            Create("fish-wando-hang", "완도항 방파제", "전남", 34.3168, 126.7582, Terrain.Coastal, Activity.Fishing),
            Create("fish-jindo-seomang", "진도 서망항 방파제", "전남", 34.3712, 126.1322, Terrain.Coastal, Activity.Fishing),
            Create("fish-haenam-ttangkkeut", "해남 땅끝 갈두항 방파제", "전남", 34.2981, 126.5330, Terrain.Coastal, Activity.Fishing),
            Create("fish-muan-holtong", "무안 홀통 방파제", "전남", 35.0609, 126.3327, Terrain.Coastal, Activity.Fishing),

            // 경남·부산·울산
            Create("fish-namhae-mijo", "남해 미조항 방파제", "경남", 34.7145, 128.0481, Terrain.Coastal, Activity.Fishing),
            Create("fish-namhae-mulgeon", "남해 물건항 방파제", "경남", 34.7945, 128.0468, Terrain.Coastal, Activity.Fishing),
            Create("fish-sacheon-samcheonpo", "사천 삼천포 팔포 방파제", "경남", 34.9255, 128.0752, Terrain.Coastal, Activity.Fishing),
            Create("fish-tongyeong-sanyang", "통영 산양읍 삼덕항", "경남", 34.8124, 128.3688, Terrain.Coastal, Activity.Fishing),
            Create("fish-tongyeong-hansan", "통영 한산도 제승당 선착장", "경남", 34.7966, 128.4774, Terrain.Coastal, Activity.Fishing),
            Create("fish-geoje-jisepo", "거제 지세포 방파제", "경남", 34.8323, 128.7042, Terrain.Coastal, Activity.Fishing),
            Create("fish-geoje-jangseungpo", "거제 장승포 방파제", "경남", 34.8648, 128.7263, Terrain.Coastal, Activity.Fishing),
            Create("fish-geoje-geunpo", "거제 근포항 갯바위", "경남", 34.7180, 128.6042, Terrain.Coastal, Activity.Fishing),
            Create("fish-changwon-jinhae", "창원 진해 속천항 방파제", "경남", 35.1376, 128.7019, Terrain.Coastal, Activity.Fishing),
            Create("fish-busan-gijang-daebyeon", "부산 기장 대변항 방파제", "부산", 35.2233, 129.2289, Terrain.Coastal, Activity.Fishing),
            Create("fish-busan-yeongdo-taejongdae", "부산 영도 태종대 하리 방파제", "부산", 35.0663, 129.0802, Terrain.Coastal, Activity.Fishing),
            Create("fish-busan-dadaepo", "부산 다대포 낫개 방파제", "부산", 35.0558, 128.9708, Terrain.Coastal, Activity.Fishing),
            Create("fish-busan-oryukdo", "부산 오륙도 일자 방파제", "부산", 35.0987, 129.1243, Terrain.Coastal, Activity.Fishing),
            Create("fish-ulsan-bangeojin", "울산 방어진 슬도 방파제", "울산", 35.4807, 129.4337, Terrain.Coastal, Activity.Fishing),
            Create("fish-ulsan-jeongja", "울산 정자항 북방파제", "울산", 35.6227, 129.4404, Terrain.Coastal, Activity.Fishing),

            // 동해·경북·강원
            Create("fish-gyeongju-gampo", "경주 감포항 방파제", "경북", 35.8027, 129.5059, Terrain.Coastal, Activity.Fishing),
            Create("fish-pohang-guryongpo", "포항 구룡포 방파제", "경북", 35.9896, 129.5618, Terrain.Coastal, Activity.Fishing),
            Create("fish-pohang-yeongilman", "포항 영일만 신항 방파제", "경북", 36.1103, 129.4357, Terrain.Coastal, Activity.Fishing),
            Create("fish-yeongdeok-chuksan", "영덕 축산항 방파제", "경북", 36.5082, 129.4488, Terrain.Coastal, Activity.Fishing),
            Create("fish-uljin-jukbyeon", "울진 죽변항 방파제", "경북", 37.0548, 129.4237, Terrain.Coastal, Activity.Fishing),
            Create("fish-samcheok-imwon", "삼척 임원항 방파제", "강원", 37.2286, 129.3458, Terrain.Coastal, Activity.Fishing),
            Create("fish-donghae-mukho", "동해 묵호항 방파제", "강원", 37.5515, 129.1180, Terrain.Coastal, Activity.Fishing),
            Create("fish-gangneung-sacheonjin", "강릉 사천진항 방파제", "강원", 37.8371, 128.8768, Terrain.Coastal, Activity.Fishing),
            Create("fish-yangyang-naksan", "양양 전진항 방파제", "강원", 38.1202, 128.6365, Terrain.Coastal, Activity.Fishing),
            Create("fish-goseong-geojin", "고성 거진항 방파제", "강원", 38.4452, 128.4581, Terrain.Coastal, Activity.Fishing),

            // 제주
            Create("fish-jeju-aewol", "제주 애월항 방파제", "제주", 33.4651, 126.3228, Terrain.Coastal, Activity.Fishing),
            Create("fish-jeju-moseulpo", "제주 모슬포 운진항 방파제", "제주", 33.2179, 126.2508, Terrain.Coastal, Activity.Fishing),
            Create("fish-jeju-seogwipo-beophwan", "서귀포 법환포구 방파제", "제주", 33.2358, 126.5125, Terrain.Coastal, Activity.Fishing),
            Create("fish-jeju-gimnyeong", "제주 김녕항 방파제", "제주", 33.5579, 126.7597, Terrain.Coastal, Activity.Fishing)
        ];
        list.AddRange(extraFishing);

        // 3. 전국 주요 캠핑장·차박지 30곳
        PointOfInterest[] extraCamping =
        [
            Create("camp-seoul-nanji", "서울 난지캠핑장", "서울", 37.5701, 126.8726, Terrain.Inland, Activity.Camping),
            Create("camp-seoul-jungnang", "서울 중랑캠핑숲", "서울", 37.6042, 127.1095, Terrain.Inland, Activity.Camping),
            Create("camp-gyeonggi-yeoncheon-jae", "연천 재인폭포 오토캠핑장", "경기", 38.0749, 127.0908, Terrain.Inland, Activity.Camping),
            Create("camp-gyeonggi-gapyeong-yumyeong", "가평 유명산 자연휴양림 캠핑장", "경기", 37.5964, 127.4859, Terrain.Mountain, Activity.Camping),
            Create("camp-gyeonggi-yangpyeong-saneum", "양평 산음자연휴양림 캠핑장", "경기", 37.6020, 127.5704, Terrain.Mountain, Activity.Camping),
            Create("camp-gyeonggi-yeoju-ipo", "여주 이포보 오토캠핑장", "경기", 37.3991, 127.5425, Terrain.Inland, Activity.Camping),
            Create("camp-gyeonggi-paju-imjingak", "파주 평화누리 캠핑장", "경기", 37.8902, 126.7422, Terrain.Inland, Activity.Camping),
            Create("camp-incheon-ganghwa-hamheo", "강화 함허동천 야영장", "인천", 37.6054, 126.4472, Terrain.Mountain, Activity.Camping),
            Create("camp-gangwon-gangneung-yeon", "강릉 연곡해변 솔향기캠핑장", "강원", 37.8669, 128.8511, Terrain.Coastal, Activity.Camping),
            Create("camp-gangwon-yangyang-osai", "양양 오색그린야드 캠핑권", "강원", 38.0772, 128.4451, Terrain.Mountain, Activity.Camping),
            Create("camp-gangwon-inje-baekdam", "인제 백담계곡 캠핑권", "강원", 38.1945, 128.3471, Terrain.Mountain, Activity.Camping),
            Create("camp-gangwon-pyeongchang-heung", "평창 흥정계곡 캠핑장", "강원", 37.6695, 128.3522, Terrain.Mountain, Activity.Camping),
            Create("camp-gangwon-yeongwol-beop", "영월 법흥계곡 캠핑권", "강원", 37.3389, 128.2571, Terrain.Mountain, Activity.Camping),
            Create("camp-gangwon-chuncheon-out", "춘천 박사마을 글램핑·캠핑장", "강원", 37.9057, 127.6845, Terrain.Inland, Activity.Camping),
            Create("camp-chungbuk-danyang-dari", "단양 다리안관광지 캠핑장", "충북", 36.9685, 128.4041, Terrain.Mountain, Activity.Camping),
            Create("camp-chungbuk-jecheon-deok", "제천 덕동계곡 캠핑장", "충북", 37.1636, 128.0574, Terrain.Mountain, Activity.Camping),
            Create("camp-chungbuk-goesan-hwayang", "괴산 화양계곡 캠핑권", "충북", 36.6708, 127.8266, Terrain.Mountain, Activity.Camping),
            Create("camp-chungnam-taean-hakam", "태안 학암포 오토캠핑장", "충남", 36.8979, 126.2007, Terrain.Coastal, Activity.Camping),
            Create("camp-chungnam-seocheon-chun", "서천 춘장대 솔내음 캠핑장", "충남", 36.1667, 126.5293, Terrain.Coastal, Activity.Camping),
            Create("camp-jeonbuk-muju-deogyu", "무주 덕유대 야영장", "전북", 35.8861, 127.7720, Terrain.Mountain, Activity.Camping),
            Create("camp-jeonbuk-buan-gosapo", "부안 고사포 야영장", "전북", 35.6619, 126.5125, Terrain.Coastal, Activity.Camping),
            Create("camp-jeonnam-gurye-hyeon", "구례 지리산 화엄사 야영장", "전남", 35.2570, 127.4978, Terrain.Mountain, Activity.Camping),
            Create("camp-jeonnam-suncheon-nagan", "순천 주암호 캠핑장", "전남", 35.0252, 127.2464, Terrain.Inland, Activity.Camping),
            Create("camp-gyeongbuk-mungyeong-sae", "문경새재 국민여가캠핑장", "경북", 36.7595, 128.0785, Terrain.Mountain, Activity.Camping),
            Create("camp-gyeongbuk-gyeongju-oryu", "경주 오류캠핑장", "경북", 35.8180, 129.5126, Terrain.Coastal, Activity.Camping),
            Create("camp-gyeongnam-hapcheon-hwang", "합천 황매산 오토캠핑장", "경남", 35.4895, 127.9776, Terrain.Mountain, Activity.Camping),
            Create("camp-gyeongnam-namhae-pyeon", "남해 편백자연휴양림 야영장", "경남", 34.7623, 128.0209, Terrain.Mountain, Activity.Camping),
            Create("camp-ulsan-daewangam", "울산 대왕암공원 오토캠핑장", "울산", 35.4933, 129.4394, Terrain.Coastal, Activity.Camping),
            Create("camp-busan-hwamyeong", "부산 화명생태공원 오토캠핑장", "부산", 35.2286, 129.0046, Terrain.Inland, Activity.Camping),
            Create("camp-jeju-hyupjae", "제주 협재·금능 야영장", "제주", 33.3905, 126.2356, Terrain.Coastal, Activity.Camping)
        ];
        list.AddRange(extraCamping);

        // 4. 전국 100대 명산·주요 등산 코스 30곳
        PointOfInterest[] extraHiking =
        [
            Create("hike-seoul-dobongsan", "도봉산 신선대", "서울", 37.6989, 127.0153, Terrain.Mountain, Activity.Hiking),
            Create("hike-seoul-achasan", "아차산·용마산 능선", "서울", 37.5714, 127.1014, Terrain.Mountain, Activity.Hiking),
            Create("hike-seoul-cheonggyesan", "청계산 매봉", "서울", 37.4328, 127.0430, Terrain.Mountain, Activity.Hiking),
            Create("hike-seoul-inwangsan", "인왕산 정상", "서울", 37.5849, 126.9578, Terrain.Mountain, Activity.Hiking),
            Create("hike-gyeonggi-suraksan", "수락산 주봉", "경기", 37.6991, 127.0815, Terrain.Mountain, Activity.Hiking),
            Create("hike-gyeonggi-soyosans", "동두천 소요산 자재암", "경기", 37.9453, 127.0882, Terrain.Mountain, Activity.Hiking),
            Create("hike-gyeonggi-myeongseongsan", "포천 명성산 억새군락지", "경기", 38.0956, 127.3504, Terrain.Mountain, Activity.Hiking),
            Create("hike-gyeonggi-yongmunsan", "양평 용문산 백운봉", "경기", 37.5540, 127.5471, Terrain.Mountain, Activity.Hiking),
            Create("hike-gyeonggi-chukryeongsan", "남양주 축령산", "경기", 37.7521, 127.3143, Terrain.Mountain, Activity.Hiking),
            Create("hike-gangwon-taebaeksan", "태백산 천제단", "강원", 37.0964, 128.9163, Terrain.Mountain, Activity.Hiking),
            Create("hike-gangwon-balwangsan", "평창 발왕산", "강원", 37.6248, 128.6986, Terrain.Mountain, Activity.Hiking),
            Create("hike-gangwon-galiwangsan", "정선 가리왕산", "강원", 37.4608, 128.5631, Terrain.Mountain, Activity.Hiking),
            Create("hike-gangwon-samaksan", "춘천 삼악산 등선폭포", "강원", 37.8442, 127.6435, Terrain.Mountain, Activity.Hiking),
            Create("hike-gangwon-bangtaesan", "인제 방태산 아침가리", "강원", 37.8891, 128.3627, Terrain.Mountain, Activity.Hiking),
            Create("hike-chungbuk-sobaeksan", "단양 소백산 비로봉", "충북", 36.9574, 128.4850, Terrain.Mountain, Activity.Hiking),
            Create("hike-chungbuk-chilyeongsan", "괴산 칠보산 쌍곡계곡", "충북", 36.7336, 127.8935, Terrain.Mountain, Activity.Hiking),
            Create("hike-chungnam-chilgapsan", "청양 칠갑산", "충남", 36.4143, 126.8819, Terrain.Mountain, Activity.Hiking),
            Create("hike-chungnam-deoksungsan", "예산 덕숭산 수덕사", "충남", 36.6634, 126.6219, Terrain.Mountain, Activity.Hiking),
            Create("hike-jeonbuk-maisan", "진안 마이산 탑사", "전북", 35.7591, 127.4133, Terrain.Mountain, Activity.Hiking),
            Create("hike-jeonbuk-daedunsan", "완주 대둔산 구름다리", "전북", 36.1257, 127.3204, Terrain.Mountain, Activity.Hiking),
            Create("hike-jeonbuk-moaksan", "김제 모악산 금산사", "전북", 35.7294, 127.0846, Terrain.Mountain, Activity.Hiking),
            Create("hike-jeonnam-wolchulsan", "영암 월출산 천황봉", "전남", 34.7670, 126.7044, Terrain.Mountain, Activity.Hiking),
            Create("hike-jeonnam-jogyesan", "순천 조계산 선암사", "전남", 35.0029, 127.3309, Terrain.Mountain, Activity.Hiking),
            Create("hike-gyeongbuk-geumosan", "구미 금오산 현월봉", "경북", 36.0914, 128.3005, Terrain.Mountain, Activity.Hiking),
            Create("hike-gyeongbuk-cheongnyangsan", "봉화 청량산 하늘다리", "경북", 36.7916, 128.9129, Terrain.Mountain, Activity.Hiking),
            Create("hike-daegu-biseulsan", "대구 비슬산 대견사", "대구", 35.7166, 128.5227, Terrain.Mountain, Activity.Hiking),
            Create("hike-gyeongnam-jirisan-cheon", "산청 지리산 천왕봉(중산리)", "경남", 35.3369, 127.7306, Terrain.Mountain, Activity.Hiking),
            Create("hike-ulsan-ganwoljae", "울산 영남알프스 간월재", "울산", 35.5425, 129.0432, Terrain.Mountain, Activity.Hiking),
            Create("hike-busan-geumjeongsan", "부산 금정산 고당봉", "부산", 35.2800, 129.0510, Terrain.Mountain, Activity.Hiking),
            Create("hike-jeju-hallasan-yeongsil", "한라산 영실코스 윗세오름", "제주", 33.3622, 126.5179, Terrain.Mountain, Activity.Hiking)
        ];
        list.AddRange(extraHiking);

        // 5. 전국 주요 러닝 코스 20곳 (한강·호수·강변·트랙)
        PointOfInterest[] extraRunning =
        [
            Create("run-seoul-banpo", "반포 한강공원 잠수교 코스", "서울", 37.5103, 126.9960, Terrain.Urban, Activity.Running),
            Create("run-seoul-ttukseom", "뚝섬 한강공원 러닝코스", "서울", 37.5293, 127.0699, Terrain.Urban, Activity.Running),
            Create("run-seoul-jamsil", "잠실 석촌호수 2.5km 순환", "서울", 37.5086, 127.1026, Terrain.Urban, Activity.Running),
            Create("run-seoul-olympic", "올림픽공원 몽촌토성 러닝", "서울", 37.5209, 127.1215, Terrain.Urban, Activity.Running),
            Create("run-seoul-namsan", "남산 북측순환로 러닝", "서울", 37.5540, 126.9927, Terrain.Urban, Activity.Running),
            Create("run-seoul-yangjaecheon", "양재천 영동1~6교 코스", "서울", 37.4793, 127.0435, Terrain.Urban, Activity.Running),
            Create("run-seoul-seoulforest", "서울숲·중랑천 합수부", "서울", 37.5444, 127.0374, Terrain.Urban, Activity.Running),
            Create("run-gyeonggi-bundang-tan", "성남 탄천 정자~야탑 코스", "경기", 37.3827, 127.1160, Terrain.Urban, Activity.Running),
            Create("run-gyeonggi-suwon-gwanggyo", "수원 광교호수공원 순환", "경기", 37.2836, 127.0663, Terrain.Urban, Activity.Running),
            Create("run-gyeonggi-hanam-misa", "하남 미사경정공원 러닝", "경기", 37.5679, 127.2023, Terrain.Urban, Activity.Running),
            Create("run-incheon-arabaetgil", "인천 아라뱃길 정서진 코스", "인천", 37.5600, 126.6020, Terrain.Urban, Activity.Running),
            Create("run-gangwon-chuncheon-uiam", "춘천 의암호 수변 러닝길", "강원", 37.8825, 127.7025, Terrain.Inland, Activity.Running),
            Create("run-chungbuk-cheongju-musim", "청주 무심천 러닝코스", "충북", 36.6358, 127.4820, Terrain.Urban, Activity.Running),
            Create("run-chungnam-cheonan-cheon", "천안 천호지 단대호수 순환", "충남", 36.8351, 127.1711, Terrain.Urban, Activity.Running),
            Create("run-jeonbuk-jeonju-cheon", "전주천 한옥마을 수변코스", "전북", 35.8124, 127.1520, Terrain.Urban, Activity.Running),
            Create("run-daegu-sincheon", "대구 신천대로 수변 러닝길", "대구", 35.8645, 128.6095, Terrain.Urban, Activity.Running),
            Create("run-gyeongbuk-pohang-yeongildae", "포항 영일대 해변 러닝코스", "경북", 36.0563, 129.3782, Terrain.Coastal, Activity.Running),
            Create("run-gyeongnam-changwon-yongji", "창원 용지호수 순환코스", "경남", 35.2314, 128.6852, Terrain.Urban, Activity.Running),
            Create("run-busan-oncheoncheon", "부산 온천천 시민공원 러닝", "부산", 35.1977, 129.0870, Terrain.Urban, Activity.Running),
            Create("run-jeju-tapdong", "제주 탑동·용담 해안도로 러닝", "제주", 33.5162, 126.5204, Terrain.Coastal, Activity.Running)
        ];
        list.AddRange(extraRunning);

        return [.. list];
    }
}
