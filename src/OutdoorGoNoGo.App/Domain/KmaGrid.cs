namespace OutdoorGoNoGo.App.Domain;

public static class KmaGrid
{
    private const double EarthRadiusKm = 6371.00877;
    private const double GridSpacingKm = 5.0;
    private const double StandardLat1Deg = 30.0;
    private const double StandardLat2Deg = 60.0;
    private const double OriginLonDeg = 126.0;
    private const double OriginLatDeg = 38.0;
    private const double OriginX = 43.0;
    private const double OriginY = 136.0;
    private const double DegToRad = Math.PI / 180.0;

    private static readonly double Re = EarthRadiusKm / GridSpacingKm;
    private static readonly double Sn;
    private static readonly double Sf;
    private static readonly double Ro;

    static KmaGrid()
    {
        var slat1 = StandardLat1Deg * DegToRad;
        var slat2 = StandardLat2Deg * DegToRad;
        var olat = OriginLatDeg * DegToRad;

        var sn = Math.Tan(Math.PI * 0.25 + slat2 * 0.5) / Math.Tan(Math.PI * 0.25 + slat1 * 0.5);
        Sn = Math.Log(Math.Cos(slat1) / Math.Cos(slat2)) / Math.Log(sn);

        var sf = Math.Tan(Math.PI * 0.25 + slat1 * 0.5);
        Sf = Math.Pow(sf, Sn) * Math.Cos(slat1) / Sn;

        var ro = Math.Tan(Math.PI * 0.25 + olat * 0.5);
        Ro = Re * Sf / Math.Pow(ro, Sn);
    }

    public static (int Nx, int Ny) ToGrid(double lat, double lon)
    {
        var ra = Math.Tan(Math.PI * 0.25 + lat * DegToRad * 0.5);
        ra = Re * Sf / Math.Pow(ra, Sn);

        var theta = lon * DegToRad - OriginLonDeg * DegToRad;
        if (theta > Math.PI)
        {
            theta -= 2.0 * Math.PI;
        }

        if (theta < -Math.PI)
        {
            theta += 2.0 * Math.PI;
        }

        theta *= Sn;

        var nx = (int)Math.Floor(ra * Math.Sin(theta) + OriginX + 0.5);
        var ny = (int)Math.Floor(Ro - ra * Math.Cos(theta) + OriginY + 0.5);
        return (nx, ny);
    }
}
