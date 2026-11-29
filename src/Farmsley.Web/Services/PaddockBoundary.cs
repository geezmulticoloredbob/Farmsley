using System.Text.Json;

namespace Farmsley.Web.Services;

/// <summary>
/// A paddock outline drawn on the map, stored as a GeoJSON Polygon (outer ring only, [longitude, latitude] pairs).
/// The area is worked out here rather than in the browser so it can be tested and trusted.
/// </summary>
public sealed class PaddockBoundary
{
    // WGS84 equatorial radius, as used by Leaflet and most web maps for spherical area.
    private const double EarthRadiusMetres = 6_378_137;

    private PaddockBoundary(IReadOnlyList<(double Lng, double Lat)> ring) => Ring = ring;

    /// <summary>The outline's corners in order, without repeating the first point at the end.</summary>
    public IReadOnlyList<(double Lng, double Lat)> Ring { get; }

    /// <summary>Reads a GeoJSON Polygon; returns null with a reason if it isn't a usable outline.</summary>
    public static PaddockBoundary? TryParse(string? geoJson, out string? problem)
    {
        problem = null;
        if (string.IsNullOrWhiteSpace(geoJson))
        {
            problem = "No boundary was drawn.";
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(geoJson);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("type", out var type) || type.GetString() != "Polygon"
                || !root.TryGetProperty("coordinates", out var rings) || rings.ValueKind != JsonValueKind.Array || rings.GetArrayLength() == 0)
            {
                problem = "The boundary must be a single polygon.";
                return null;
            }

            var ring = new List<(double Lng, double Lat)>();
            foreach (var point in rings[0].EnumerateArray())
            {
                if (point.ValueKind != JsonValueKind.Array || point.GetArrayLength() < 2)
                {
                    problem = "The boundary has an unreadable point.";
                    return null;
                }
                var lng = point[0].GetDouble();
                var lat = point[1].GetDouble();
                if (lng is < -180 or > 180 || lat is < -90 or > 90)
                {
                    problem = "The boundary has a point off the map.";
                    return null;
                }
                ring.Add((lng, lat));
            }

            // GeoJSON closes rings by repeating the first point; drop it so each corner appears once.
            if (ring.Count > 1 && ring[0] == ring[^1]) ring.RemoveAt(ring.Count - 1);
            if (ring.Distinct().Count() < 3)
            {
                problem = "A boundary needs at least three corners.";
                return null;
            }
            return new PaddockBoundary(ring);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            problem = "The boundary couldn't be read.";
            return null;
        }
    }

    /// <summary>Area on the Earth's surface in hectares, rounded to 2 decimal places.</summary>
    public decimal AreaHectares()
    {
        // Spherical polygon area (Chamberlain & Duquette), the same method Leaflet.draw and Turf use.
        double sum = 0;
        for (var i = 0; i < Ring.Count; i++)
        {
            var (lng1, lat1) = Ring[i];
            var (lng2, lat2) = Ring[(i + 1) % Ring.Count];
            sum += ToRadians(lng2 - lng1) * (2 + Math.Sin(ToRadians(lat1)) + Math.Sin(ToRadians(lat2)));
        }
        var squareMetres = Math.Abs(sum * EarthRadiusMetres * EarthRadiusMetres / 2);
        return Math.Round((decimal)(squareMetres / 10_000), 2);
    }

    private static double ToRadians(double degrees) => degrees * Math.PI / 180;
}
