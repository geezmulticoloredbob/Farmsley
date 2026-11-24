using System.ComponentModel.DataAnnotations;

namespace Farmsley.Web.Domain;

/// <summary>
/// A status admins maintain in Settings, such as Active, Sold or Agisted.
/// On-farm statuses count towards the herd: dashboard totals, paddock head counts, withholding and health lists.
/// </summary>
public class AnimalStatus
{
    public int Id { get; set; }

    [Required, MaxLength(50)]
    public string Name { get; set; } = "";

    public bool OnFarm { get; set; }
}
