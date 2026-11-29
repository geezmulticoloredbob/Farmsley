using Farmsley.Web.Services;

namespace Farmsley.Tests.Services;

public class PaddockBoundaryTests
{
    /// <summary>A GeoJSON polygon from [longitude, latitude] corners, closed by repeating the first.</summary>
    public static string Polygon(params (double Lng, double Lat)[] corners) =>
        "{\"type\":\"Polygon\",\"coordinates\":[[" +
        string.Join(",", corners.Append(corners[0]).Select(c => FormattableString.Invariant($"[{c.Lng},{c.Lat}]"))) +
        "]]}";

    // About 1.1 km square on the equator; a lat/long rectangle has an exact spherical area to check against.
    private static readonly string EquatorSquare = Polygon((0, 0), (0.01, 0), (0.01, 0.01), (0, 0.01));

    [Fact]
    public void AreaHectares_MatchesTheSphericalArea()
    {
        Assert.Equal(123.92m, Parse(EquatorSquare).AreaHectares());
    }

    [Fact]
    public void AreaHectares_ShrinksAwayFromTheEquator()
    {
        // The same 0.01° square near Canberra is narrower east to west.
        var canberra = Polygon((149, -35), (149.01, -35), (149.01, -35.01), (149, -35.01));

        Assert.Equal(101.50m, Parse(canberra).AreaHectares());
    }

    [Fact]
    public void AreaHectares_DoesNotDependOnDrawingDirection()
    {
        var reversed = Polygon((0, 0.01), (0.01, 0.01), (0.01, 0), (0, 0));

        Assert.Equal(Parse(EquatorSquare).AreaHectares(), Parse(reversed).AreaHectares());
    }

    [Fact]
    public void TryParse_DropsTheClosingPoint()
    {
        Assert.Equal(4, Parse(EquatorSquare).Ring.Count);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"type\":\"Point\",\"coordinates\":[0,0]}")]
    [InlineData("{\"type\":\"Polygon\",\"coordinates\":[]}")]
    [InlineData("{\"type\":\"Polygon\",\"coordinates\":[[[0,0],[1,1],[0,0]]]}")]
    [InlineData("{\"type\":\"Polygon\",\"coordinates\":[[[0,0],[1,0],[0,0],[1,0],[0,0]]]}")]
    [InlineData("{\"type\":\"Polygon\",\"coordinates\":[[[0,0],[200,0],[1,1],[0,0]]]}")]
    [InlineData("{\"type\":\"Polygon\",\"coordinates\":[[[0,0],[\"a\",0],[1,1],[0,0]]]}")]
    public void TryParse_RejectsUnusableOutlines(string? geoJson)
    {
        Assert.Null(PaddockBoundary.TryParse(geoJson, out var problem));
        Assert.False(string.IsNullOrEmpty(problem));
    }

    private static PaddockBoundary Parse(string geoJson)
    {
        var boundary = PaddockBoundary.TryParse(geoJson, out var problem);
        Assert.True(boundary is not null, problem);
        return boundary;
    }
}
