using OutdoorGoNoGo.App.Domain;

namespace OutdoorGoNoGo.Tests;

public sealed class SpotCatalogTests
{
    [Fact]
    public void KmaGrid_SeoulCityHall_Returns60And127()
    {
        var (nx, ny) = KmaGrid.ToGrid(37.5665, 126.9780);

        Assert.Equal(60, nx);
        Assert.Equal(127, ny);
    }

    [Fact]
    public void SpotCatalog_Contains60UniqueSpotsAcrossAll17Sido()
    {
        Assert.Equal(60, SpotCatalog.All.Count);
        Assert.Equal(60, SpotCatalog.ById.Count);

        var sidos = SpotCatalog.All.Select(static s => s.SidoName).Distinct(StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
        string[] expectedSidos =
        [
            "서울", "부산", "대구", "인천", "광주", "대전", "울산", "세종",
            "경기", "강원", "충북", "충남", "전북", "전남", "경북", "경남", "제주"
        ];
        foreach (var sido in expectedSidos)
        {
            Assert.Contains(sido, sidos);
        }
    }

    [Fact]
    public void SpotCatalog_AllCoastalSpotsHaveOceanStation_AndValidGrid()
    {
        var coastalSpots = SpotCatalog.All.Where(static s => s.Terrain == Terrain.Coastal).ToList();
        Assert.NotEmpty(coastalSpots);
        Assert.All(coastalSpots, static s => Assert.False(string.IsNullOrWhiteSpace(s.OceanStation)));
        Assert.All(SpotCatalog.All, static s =>
        {
            Assert.InRange(s.Nx, 1, 149);
            Assert.InRange(s.Ny, 1, 253);
        });
    }

    [Fact]
    public void SpotCatalog_Nearest_SeoulCoordinates_ReturnsSeoulSpot()
    {
        var nearest = SpotCatalog.Nearest(37.5665, 126.9780);

        Assert.Equal("서울", nearest.SidoName);
    }

    [Fact]
    public void SpotCatalog_Nearest_BusanHaeundae_ReturnsCoastalBusanSpot()
    {
        var nearest = SpotCatalog.Nearest(35.1587, 129.1604);

        Assert.Equal("부산", nearest.SidoName);
        Assert.Equal(Terrain.Coastal, nearest.Terrain);
    }
}
