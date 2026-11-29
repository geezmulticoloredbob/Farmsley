using System.ComponentModel.DataAnnotations;

namespace Farmsley.Web.Domain;

public class Paddock
{
    public int Id { get; set; }

    [Required, MaxLength(100)]
    public string Name { get; set; } = "";

    /// <summary>Worked out from <see cref="Boundary"/> when one is drawn. Older paddocks may still have a hand-entered value.</summary>
    [Range(0, 100_000)]
    public decimal? AreaHectares { get; set; }

    /// <summary>The outline drawn on the paddock map, as a GeoJSON Polygon; see <see cref="Services.PaddockBoundary"/>.</summary>
    public string? Boundary { get; set; }

    public string? Notes { get; set; }

    public List<Animal> Animals { get; set; } = [];
}
