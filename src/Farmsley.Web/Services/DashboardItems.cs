using Farmsley.Web.Data;
using Farmsley.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace Farmsley.Web.Services;

public enum DashboardItemKind
{
    /// <summary>A small number tile in the top row.</summary>
    Card,
    /// <summary>A table below the cards.</summary>
    List
}

public record DashboardItem(string Key, string Title, DashboardItemKind Kind, bool VisibleByDefault);

public record DashboardLayoutEntry(DashboardItem Item, bool Visible);

/// <summary>Everything the dashboard can show, and the admin's choice of which items appear and in what order.</summary>
public class DashboardItems(IDbContextFactory<ApplicationDbContext> dbFactory)
{
    public const string HeadOnFarm = "head-on-farm";
    public const string Paddocks = "paddocks";
    public const string InWithholding = "in-withholding";
    public const string Pregnant = "pregnant";
    public const string HeadByClass = "head-by-class";
    public const string NotInPaddock = "not-in-paddock";
    public const string HealthLast30Days = "health-30-days";
    public const string MovementsLast30Days = "movements-30-days";
    public const string WithholdingList = "withholding-list";
    public const string RecentHealth = "recent-health";
    public const string RecentMovements = "recent-movements";

    /// <summary>In default order. The first three cards and first two lists are the original dashboard.</summary>
    public static IReadOnlyList<DashboardItem> All { get; } =
    [
        new(HeadOnFarm, "Head on farm", DashboardItemKind.Card, true),
        new(Paddocks, "Paddocks", DashboardItemKind.Card, true),
        new(InWithholding, "In withholding", DashboardItemKind.Card, true),
        new(Pregnant, "Pregnant", DashboardItemKind.Card, false),
        new(HeadByClass, "Head by class", DashboardItemKind.Card, false),
        new(NotInPaddock, "On farm, not in a paddock", DashboardItemKind.Card, false),
        new(HealthLast30Days, "Health records (last 30 days)", DashboardItemKind.Card, false),
        new(MovementsLast30Days, "Movements (last 30 days)", DashboardItemKind.Card, false),
        new(WithholdingList, "Withholding — do not sell", DashboardItemKind.List, true),
        new(RecentHealth, "Recent health records", DashboardItemKind.List, true),
        new(RecentMovements, "Recent movements", DashboardItemKind.List, false),
    ];

    /// <summary>Every item in display order, with whether it is shown.</summary>
    public async Task<List<DashboardLayoutEntry>> GetLayoutAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var saved = await db.DashboardItemSettings.ToDictionaryAsync(s => s.Key);

        return All
            .Select((item, defaultOrder) => saved.TryGetValue(item.Key, out var s)
                ? (Entry: new DashboardLayoutEntry(item, s.Visible), Order: s.SortOrder)
                : (Entry: new DashboardLayoutEntry(item, item.VisibleByDefault), Order: defaultOrder))
            .OrderBy(x => x.Order)
            .Select(x => x.Entry)
            .ToList();
    }

    /// <summary>Saves the whole layout: the list order becomes the display order.</summary>
    public async Task SaveLayoutAsync(IEnumerable<DashboardLayoutEntry> layout)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.DashboardItemSettings.ExecuteDeleteAsync();
        db.DashboardItemSettings.AddRange(layout.Select((e, i) => new DashboardItemSetting { Key = e.Item.Key, Visible = e.Visible, SortOrder = i }));
        await db.SaveChangesAsync();
    }

    /// <summary>Forgets the admin's choices so every item goes back to its default.</summary>
    public async Task ResetAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.DashboardItemSettings.ExecuteDeleteAsync();
    }
}
