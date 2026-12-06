using OutdoorGoNoGo.App.Domain;

namespace OutdoorGoNoGo.Tests;

public sealed class PoiCatalogTests
{
    [Fact]
    public void PoiCatalog_ContainsAtLeast180UniquePois_AndIncludesAll60Spots()
    {
        Assert.True(PoiCatalog.All.Count >= 180, $"Expected >= 180 POIs, got {PoiCatalog.All.Count}");
        Assert.Equal(PoiCatalog.All.Count, PoiCatalog.ById.Count);

        foreach (var spot in SpotCatalog.All)
        {
            Assert.True(PoiCatalog.ById.ContainsKey(spot.Id), $"Base spot '{spot.Id}' must exist in PoiCatalog");
        }
    }

    [Fact]
    public void PoiCatalog_AllPoisMapToValidSpot_AndCoastalPoisMapToCoastalSpot()
    {
        foreach (var poi in PoiCatalog.All)
        {
            Assert.True(SpotCatalog.ById.TryGetValue(poi.SpotId, out var mappedSpot));
            if (poi.Terrain == Terrain.Coastal)
            {
                Assert.Equal(Terrain.Coastal, mappedSpot.Terrain);
            }
        }
    }

    [Fact]
    public void PoiCatalog_Search_FiltersByKeywordActivityAndSido()
    {
        var breakwaters = PoiCatalog.Search("방파제", Activity.Fishing);
        Assert.NotEmpty(breakwaters);
        Assert.All(breakwaters, static p => Assert.Contains("방파제", p.Name, StringComparison.Ordinal));

        var jejuPois = PoiCatalog.Search(null, null, "제주");
        Assert.NotEmpty(jejuPois);
        Assert.All(jejuPois, static p => Assert.Equal("제주", p.SidoName));
    }

    [Fact]
    public void PoiCatalog_Nearest_ReturnsClosestPoiRespectingPreferredActivity()
    {
        var nearestFishing = PoiCatalog.Nearest(35.1587, 129.1604, Activity.Fishing);
        Assert.Equal("부산", nearestFishing.SidoName);
        Assert.Equal(Terrain.Coastal, nearestFishing.Terrain);
    }
}
