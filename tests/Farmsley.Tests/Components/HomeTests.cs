using Bunit;
using Farmsley.Web.Components.Pages;
using Farmsley.Web.Domain;
using Farmsley.Web.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Farmsley.Tests.Components;

public class HomeTests : ComponentTestBase
{
    [Fact]
    public void ShowsTheDefaultItems()
    {
        Assert.Equal(
            [DashboardItems.HeadOnFarm, DashboardItems.Paddocks, DashboardItems.InWithholding, DashboardItems.WithholdingList, DashboardItems.RecentHealth],
            ShownKeys(Render<Home>()));
    }

    [Fact]
    public async Task ShowsOnlyChosenItems_InTheChosenOrder()
    {
        await Show(DashboardItems.RecentMovements, DashboardItems.Pregnant, DashboardItems.HeadOnFarm);

        // Cards always sit above lists; within each group the chosen order holds.
        Assert.Equal([DashboardItems.Pregnant, DashboardItems.HeadOnFarm, DashboardItems.RecentMovements], ShownKeys(Render<Home>()));
    }

    [Fact]
    public async Task NewCards_CountOnFarmAnimals()
    {
        AddHerd();
        await Show(DashboardItems.Pregnant, DashboardItems.NotInPaddock, DashboardItems.HeadByClass);

        var cut = Render<Home>();

        Assert.Equal("1", CardValue(cut, DashboardItems.Pregnant));     // the sold pregnant cow doesn't count
        Assert.Equal("2", CardValue(cut, DashboardItems.NotInPaddock)); // H1 and B1
        var byClass = cut.FindAll($"[data-item={DashboardItems.HeadByClass}] tr")
            .Select(r => string.Join("=", r.QuerySelectorAll("td").Select(td => td.TextContent)));
        Assert.Equal(["Cow=1", "Heifer=1", "Bull=1"], byClass);
    }

    [Fact]
    public async Task NothingChosen_SaysSo()
    {
        await Show();

        Assert.Contains("Nothing is chosen for the dashboard yet", Render<Home>().Markup);
    }

    [Fact]
    public void SettingsLink_IsShownToAdminsOnly()
    {
        Assert.DoesNotContain("Choose what", Render<Home>().Markup);

        SignInAsAdmin();
        Assert.Contains("Choose what", Render<Home>().Markup);
    }

    private void AddHerd()
    {
        using var db = Db();
        var north = new Paddock { Name = "North" };
        db.Paddocks.Add(north);
        db.SaveChanges();
        var active = Database.StatusId("Active");
        db.Animals.AddRange(
            new Animal { TagNumber = "C1", Class = AnimalClass.Cow, IsPregnant = true, CurrentPaddockId = north.Id, StatusId = active },
            new Animal { TagNumber = "H1", Class = AnimalClass.Heifer, StatusId = active },
            new Animal { TagNumber = "B1", Class = AnimalClass.Bull, StatusId = active },
            new Animal { TagNumber = "S1", Class = AnimalClass.Cow, IsPregnant = true, StatusId = Database.StatusId("Sold") });
        db.SaveChanges();
    }

    /// <summary>Saves a layout showing just these items, in this order.</summary>
    private async Task Show(params string[] keys)
    {
        var dashboard = Services.GetRequiredService<DashboardItems>();
        var layout = await dashboard.GetLayoutAsync();
        var ordered = keys.Select(k => layout.Single(e => e.Item.Key == k) with { Visible = true })
            .Concat(layout.Where(e => !keys.Contains(e.Item.Key)).Select(e => e with { Visible = false }));
        await dashboard.SaveLayoutAsync(ordered);
    }

    private static List<string> ShownKeys(IRenderedComponent<Home> cut) =>
        cut.FindAll("[data-item]").Select(e => e.GetAttribute("data-item")!).ToList();

    private static string CardValue(IRenderedComponent<Home> cut, string key) =>
        cut.Find($"[data-item={key}] .fs-2").TextContent;
}
