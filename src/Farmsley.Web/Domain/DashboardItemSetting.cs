using System.ComponentModel.DataAnnotations;

namespace Farmsley.Web.Domain;

/// <summary>
/// An admin's choice for one dashboard item: whether it shows and where.
/// Items with no row use their defaults from <see cref="Services.DashboardItems"/>, so new items can be added without data changes.
/// </summary>
public class DashboardItemSetting
{
    [Key, MaxLength(50)]
    public string Key { get; set; } = "";

    public bool Visible { get; set; }

    public int SortOrder { get; set; }
}
