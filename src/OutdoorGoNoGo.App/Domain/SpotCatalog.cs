using System.Collections.Frozen;

namespace OutdoorGoNoGo.App.Domain;

public static class SpotCatalog
{
    private const double EarthRadiusKm = 6371.0;

    private static readonly Spot[] Spots = CreateSpots();

    public static readonly FrozenDictionary<string, Spot> ById =
        Spots.ToFrozenDictionary(static s => s.Id, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<Spot> All => Spots;

    public static Spot Nearest(double lat, double lon)
    {
        var best = Spots[0];
        var bestDistance = HaversineKm(lat, lon, best.Lat, best.Lon);

        for (var i = 1; i < Spots.Length; i++)
        {
            var candidate = Spots[i];
            var distance = HaversineKm(lat, lon, candidate.Lat, candidate.Lon);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = candidate;
            }
        }

        return best;
    }

    public static double HaversineKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double degToRad = Math.PI / 180.0;
        var dLat = (lat2 - lat1) * degToRad;
        var dLon = (lon2 - lon1) * degToRad;
        var sinLat = Math.Sin(dLat * 0.5);
        var sinLon = Math.Sin(dLon * 0.5);
        var a = sinLat * sinLat + Math.Cos(lat1 * degToRad) * Math.Cos(lat2 * degToRad) * sinLon * sinLon;
        var c = 2.0 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1.0 - a));
        return EarthRadiusKm * c;
    }

    private static Spot Create(
        string id,
        string name,
        double lat,
        double lon,
        Terrain terrain,
        string sidoName,
        string airStation,
        string? oceanStation = null)
    {
        var (nx, ny) = KmaGrid.ToGrid(lat, lon);
        return new Spot(id, name, lat, lon, terrain, nx, ny, sidoName, airStation, oceanStation);
    }

    private static Spot[] CreateSpots() =>
    [
        // 서울 (4)
        Create("seoul-bukhansan", "북한산 백운대", 37.6584, 126.9780, Terrain.Mountain, "서울", "은평구"),
        Create("seoul-gwanaksan", "관악산 연주대", 37.4449, 126.9642, Terrain.Mountain, "서울", "관악구"),
        Create("seoul-yeouido", "여의도 한강공원", 37.5284, 126.9341, Terrain.Urban, "서울", "영등포구"),
        Create("seoul-noel-camp", "노을캠핑장", 37.5683, 126.8732, Terrain.Inland, "서울", "마포구"),

        // 경기 (6)
        Create("gyeonggi-jaraseom", "가평 자라섬 캠핑장", 37.8214, 127.5236, Terrain.Inland, "경기", "가평읍"),
        Create("gyeonggi-sanjung", "포천 산정호수", 38.0674, 127.3222, Terrain.Inland, "경기", "포천시"),
        Create("gyeonggi-dumulmeori", "양평 두물머리", 37.5335, 127.3168, Terrain.Inland, "경기", "양평읍"),
        Create("gyeonggi-gwanggyosan", "수원 광교산", 37.3389, 127.0185, Terrain.Mountain, "경기", "영통구"),
        Create("gyeonggi-gungpyeong", "화성 궁평항", 37.1169, 126.6806, Terrain.Coastal, "경기", "화성시", "DT_0002"),
        Create("gyeonggi-ilsan-lake", "일산 호수공원", 37.6562, 126.7660, Terrain.Urban, "경기", "일산동구"),

        // 인천 (4)
        Create("incheon-eulwangni", "을왕리 해수욕장", 37.4475, 126.3724, Terrain.Coastal, "인천", "영종", "DT_0001"),
        Create("incheon-yeongheung", "영흥도 진두항", 37.2557, 126.4981, Terrain.Coastal, "인천", "옹진", "DT_0043"),
        Create("incheon-manisan", "강화 마니산", 37.6095, 126.4337, Terrain.Mountain, "인천", "강화"),
        Create("incheon-songdo", "송도 센트럴파크", 37.3925, 126.6401, Terrain.Urban, "인천", "연수구"),

        // 강원 (7)
        Create("gangwon-seoraksan", "설악산 소공원", 38.1726, 128.4852, Terrain.Mountain, "강원", "속초시"),
        Create("gangwon-odaesan", "오대산 월정사", 37.7313, 128.5931, Terrain.Mountain, "강원", "평창군"),
        Create("gangwon-chiaksan", "치악산 구룡사", 37.3958, 128.0513, Terrain.Mountain, "강원", "원주시"),
        Create("gangwon-sokcho-port", "속초 외옹치 방파제", 38.1846, 128.6064, Terrain.Coastal, "강원", "속초시", "DT_0012"),
        Create("gangwon-gyeongpo", "강릉 경포해변", 37.8058, 128.9077, Terrain.Coastal, "강원", "강릉시", "DT_0006"),
        Create("gangwon-jukdo", "양양 죽도해변", 37.9712, 128.7586, Terrain.Coastal, "강원", "양양군", "DT_0012"),
        Create("gangwon-hongcheon", "홍천강 팔봉산 캠핑권", 37.6946, 127.6974, Terrain.Inland, "강원", "홍천군"),

        // 충북 (3)
        Create("chungbuk-songnisan", "속리산 법주사", 36.5422, 127.8331, Terrain.Mountain, "충북", "보은군"),
        Create("chungbuk-woraksan", "월악산 영봉", 36.8856, 128.1064, Terrain.Mountain, "충북", "제천시"),
        Create("chungbuk-chungjuho", "충주호 악어봉권", 36.9605, 128.0258, Terrain.Inland, "충북", "충주시"),

        // 충남 (4)
        Create("chungnam-mongsanpo", "태안 몽산포 해변", 36.6708, 126.2845, Terrain.Coastal, "충남", "태안군", "DT_0025"),
        Create("chungnam-daecheon", "보령 대천항", 36.3277, 126.5060, Terrain.Coastal, "충남", "보령시", "DT_0017"),
        Create("chungnam-gyeryongsan", "계룡산 동학사", 36.3532, 127.2186, Terrain.Mountain, "충남", "공주시"),
        Create("chungnam-maryang", "서천 마량포구", 36.1269, 126.4986, Terrain.Coastal, "충남", "서천군", "DT_0018"),

        // 대전 (2)
        Create("daejeon-gapcheon", "대전 갑천 엑스포 러닝코스", 36.3752, 127.3865, Terrain.Urban, "대전", "유성구"),
        Create("daejeon-jangtaesan", "대전 장태산 자연휴양림", 36.2183, 127.3408, Terrain.Mountain, "대전", "서구"),

        // 세종 (2)
        Create("sejong-lake", "세종 호수공원", 36.4979, 127.2830, Terrain.Urban, "세종", "신흥동"),
        Create("sejong-hapgang", "세종 합강캠핑장", 36.5191, 127.3264, Terrain.Inland, "세종", "연동면"),

        // 전북 (4)
        Create("jeonbuk-naejangsan", "내장산 국립공원", 35.4892, 126.8891, Terrain.Mountain, "전북", "정읍시"),
        Create("jeonbuk-deogyusan", "덕유산 무주구천동", 35.8919, 127.7758, Terrain.Mountain, "전북", "무주군"),
        Create("jeonbuk-bieung", "군산 비응항", 35.9394, 126.5335, Terrain.Coastal, "전북", "군산시", "DT_0018"),
        Create("jeonbuk-gyeokpo", "부안 격포항", 35.6223, 126.4697, Terrain.Coastal, "전북", "부안군", "DT_0024"),

        // 전남 (5)
        Create("jeonnam-odongdo", "여수 오동도 방파제", 34.7458, 127.7670, Terrain.Coastal, "전남", "여수시", "DT_0016"),
        Create("jeonnam-wando", "완도 명사십리", 34.3263, 126.8147, Terrain.Coastal, "전남", "완도군", "DT_0027"),
        Create("jeonnam-mokpo", "목포 북항 방파제", 34.8124, 126.3647, Terrain.Coastal, "전남", "목포시", "DT_0007"),
        Create("jeonnam-jirisan", "지리산 노고단", 35.2932, 127.5326, Terrain.Mountain, "전남", "구례군"),
        Create("jeonnam-damyang", "담양 메타세쿼이아 캠핑권", 35.3247, 127.0079, Terrain.Inland, "전남", "담양군"),

        // 광주 (2)
        Create("gwangju-mudeungsan", "광주 무등산 증심사", 35.1341, 126.9885, Terrain.Mountain, "광주", "동구"),
        Create("gwangju-yeongsan", "광주 영산강 러닝길", 35.1469, 126.8350, Terrain.Urban, "광주", "서구"),

        // 경북 (5)
        Create("gyeongbuk-homigot", "포항 호미곶 방파제", 36.0769, 129.5689, Terrain.Coastal, "경북", "포항시", "DT_0091"),
        Create("gyeongbuk-ganggu", "영덕 강구항", 36.3578, 129.3894, Terrain.Coastal, "경북", "영덕군", "DT_0011"),
        Create("gyeongbuk-hupo", "울진 후포항", 36.6806, 129.4547, Terrain.Coastal, "경북", "울진군", "DT_0011"),
        Create("gyeongbuk-namsan", "경주 남산", 35.7880, 129.2255, Terrain.Mountain, "경북", "경주시"),
        Create("gyeongbuk-juwangsan", "청송 주왕산", 36.3963, 129.1463, Terrain.Mountain, "경북", "청송군"),

        // 대구 (2)
        Create("daegu-palgongsan", "대구 팔공산 동화사", 35.9906, 128.7044, Terrain.Mountain, "대구", "동구"),
        Create("daegu-suseongmot", "대구 수성못 러닝코스", 35.8275, 128.6177, Terrain.Urban, "대구", "수성구"),

        // 경남 (4)
        Create("gyeongnam-tongyeong", "통영 도남항 방파제", 34.8266, 128.4357, Terrain.Coastal, "경남", "통영시", "DT_0014"),
        Create("gyeongnam-hakdong", "거제 학동 몽돌해변", 34.7736, 128.6386, Terrain.Coastal, "경남", "거제시", "DT_0014"),
        Create("gyeongnam-sangju", "남해 상주 은모래비치", 34.7212, 127.9885, Terrain.Coastal, "경남", "남해군", "DT_0016"),
        Create("gyeongnam-gayasan", "합천 가야산 해인사", 35.8012, 128.0981, Terrain.Mountain, "경남", "합천군"),

        // 울산 (2)
        Create("ulsan-ganjeolgot", "울산 간절곶", 35.3586, 129.3607, Terrain.Coastal, "울산", "울주군", "DT_0020"),
        Create("ulsan-taehwagang", "울산 태화강 국가정원", 35.5471, 129.2974, Terrain.Urban, "울산", "중구"),

        // 부산 (2)
        Create("busan-haeundae", "부산 해운대 방파제", 35.1587, 129.1604, Terrain.Coastal, "부산", "해운대구", "DT_0005"),
        Create("busan-gwangalli", "부산 광안리 해변", 35.1532, 129.1189, Terrain.Coastal, "부산", "수영구", "DT_0005"),

        // 제주 (2)
        Create("jeju-hallasan", "한라산 성판악", 33.3853, 126.6197, Terrain.Mountain, "제주", "제주시"),
        Create("jeju-seongsan", "제주 성산포 방파제", 33.4622, 126.9355, Terrain.Coastal, "제주", "성산읍", "DT_0022")
    ];
}
