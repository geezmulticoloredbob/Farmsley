using System.ComponentModel.DataAnnotations;

namespace Farmsley.Web.Domain;

public class Paddock
{
    public int Id { get; set; }

    [Required, MaxLength(100)]
    public string Name { get; set; } = "";

    [Range(0, 100_000)]
    public decimal? AreaHectares { get; set; }

    public string? Notes { get; set; }

    public List<Animal> Animals { get; set; } = [];
}
