using Farmsley.Web.Domain;
using Farmsley.Web.Services;

namespace Farmsley.Tests.Services;

public class DashboardItemsTests : IDisposable
{
    private readonly TestDatabase database = new();
    private readonly DashboardItems dashboard;

    public DashboardItemsTests() => dashboard = new DashboardItems(database.Factory);

    public void Dispose() => database.Dispose();

    [Fact]
    public void Keys_AreUnique()
    {
        Assert.Equal(DashboardItems.All.Count, DashboardItems.All.Select(i => i.Key).Distinct().Count());
    }

    [Fact]
    public async Task Default_IsTheOriginalDashboard()
    {
        var layout = await dashboard.GetLayoutAsync();

        Assert.Equal(DashboardItems.All, layout.Select(e => e.Item));
        Assert.Equal(
            [DashboardItems.HeadOnFarm, DashboardItems.Paddocks, DashboardItems.InWithholding, DashboardItems.WithholdingList, DashboardItems.RecentHealth],
            layout.Where(e => e.Visible).Select(e => e.Item.Key));
    }

    [Fact]
    public async Task SaveLayout_KeepsOrderAndVisibility()
    {
        var layout = await dashboard.GetLayoutAsync();
        layout.Reverse();
        layout = layout.Select(e => e with { Visible = e.Item.Key == DashboardItems.Pregnant }).ToList();

        await dashboard.SaveLayoutAsync(layout);
        var loaded = await dashboard.GetLayoutAsync();

        Assert.Equal(layout.Select(e => e.Item.Key), loaded.Select(e => e.Item.Key));
        Assert.Equal([DashboardItems.Pregnant], loaded.Where(e => e.Visible).Select(e => e.Item.Key));
    }

    [Fact]
    public async Task ItemsWithNoSavedChoice_UseTheirDefault()
    {
        using (var db = database.CreateContext())
        {
            // As if Pregnant had been the only item when the admin last saved.
            db.DashboardItemSettings.Add(new DashboardItemSetting { Key = DashboardItems.Pregnant, Visible = true, SortOrder = 0 });
            db.SaveChanges();
        }

        var layout = await dashboard.GetLayoutAsync();

        Assert.True(layout.Single(e => e.Item.Key == DashboardItems.Pregnant).Visible);
        Assert.True(layout.Single(e => e.Item.Key == DashboardItems.HeadOnFarm).Visible);
        Assert.False(layout.Single(e => e.Item.Key == DashboardItems.RecentMovements).Visible);
    }

    [Fact]
    public async Task SavedRowsForRemovedItems_AreIgnored()
    {
        using (var db = database.CreateContext())
        {
            db.DashboardItemSettings.Add(new DashboardItemSetting { Key = "no-longer-exists", Visible = true });
            db.SaveChanges();
        }

        Assert.Equal(DashboardItems.All.Count, (await dashboard.GetLayoutAsync()).Count);
    }

    [Fact]
    public async Task Reset_RestoresTheDefault()
    {
        var layout = await dashboard.GetLayoutAsync();
        await dashboard.SaveLayoutAsync(layout.Select(e => e with { Visible = false }));

        await dashboard.ResetAsync();

        Assert.Equal(5, (await dashboard.GetLayoutAsync()).Count(e => e.Visible));
    }
}
