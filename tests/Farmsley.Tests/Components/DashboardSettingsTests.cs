using Bunit;
using Farmsley.Web.Components.Pages.Admin;
using Farmsley.Web.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Farmsley.Tests.Components;

public class DashboardSettingsTests : ComponentTestBase
{
    [Fact]
    public async Task Ticking_ShowsTheItemOnTheDashboard()
    {
        var cut = Render<DashboardSettings>();

        cut.Find($"#show-{DashboardItems.Pregnant}").Change(true);

        Assert.True((await Layout()).Single(e => e.Item.Key == DashboardItems.Pregnant).Visible);
        Assert.Contains("Pregnant shown.", cut.Markup);
    }

    [Fact]
    public async Task Unticking_HidesTheItem()
    {
        var cut = Render<DashboardSettings>();

        cut.Find($"#show-{DashboardItems.Paddocks}").Change(false);

        Assert.False((await Layout()).Single(e => e.Item.Key == DashboardItems.Paddocks).Visible);
    }

    [Fact]
    public async Task Move_ReordersWithinCardsOrLists()
    {
        var cut = Render<DashboardSettings>();

        MoveUp(cut, DashboardItems.Paddocks).Click();
        MoveUp(cut, DashboardItems.RecentHealth).Click();

        var keys = (await Layout()).Select(e => e.Item.Key).ToList();
        Assert.True(keys.IndexOf(DashboardItems.Paddocks) < keys.IndexOf(DashboardItems.HeadOnFarm));
        Assert.True(keys.IndexOf(DashboardItems.RecentHealth) < keys.IndexOf(DashboardItems.WithholdingList));
    }

    [Fact]
    public void FirstAndLastInEachGroup_CantMoveFurther()
    {
        var cut = Render<DashboardSettings>();

        Assert.True(MoveUp(cut, DashboardItems.HeadOnFarm).HasAttribute("disabled"));
        Assert.True(MoveUp(cut, DashboardItems.WithholdingList).HasAttribute("disabled"));
        Assert.True(Row(cut, DashboardItems.RecentMovements).QuerySelector("button[title='Move down']")!.HasAttribute("disabled"));
    }

    [Fact]
    public async Task Reset_GoesBackToTheDefault()
    {
        var cut = Render<DashboardSettings>();
        cut.Find($"#show-{DashboardItems.HeadOnFarm}").Change(false);

        cut.Find("button:contains('Reset to default')").Click();

        Assert.True((await Layout()).Single(e => e.Item.Key == DashboardItems.HeadOnFarm).Visible);
        Assert.True(cut.Find($"#show-{DashboardItems.HeadOnFarm}").HasAttribute("checked"));
    }

    private Task<List<DashboardLayoutEntry>> Layout() => Services.GetRequiredService<DashboardItems>().GetLayoutAsync();

    private static AngleSharp.Dom.IElement Row(IRenderedComponent<DashboardSettings> cut, string key) =>
        cut.Find($"tr[data-item={key}]");

    private static AngleSharp.Dom.IElement MoveUp(IRenderedComponent<DashboardSettings> cut, string key) =>
        Row(cut, key).QuerySelector("button[title='Move up']")!;
}
