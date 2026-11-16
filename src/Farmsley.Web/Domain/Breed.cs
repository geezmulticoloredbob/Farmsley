using System.ComponentModel.DataAnnotations;

namespace Farmsley.Web.Domain;

/// <summary>A breed admins maintain in Settings; animals pick from this list.</summary>
public class Breed
{
    public int Id { get; set; }

    [Required, MaxLength(100)]
    public string Name { get; set; } = "";
}
