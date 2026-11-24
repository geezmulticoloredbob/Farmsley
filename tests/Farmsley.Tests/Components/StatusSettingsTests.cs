using Bunit;
using Farmsley.Web.Components.Pages.Admin;
using Farmsley.Web.Domain;

namespace Farmsley.Tests.Components;

public class StatusSettingsTests : ComponentTestBase
{
    [Fact]
    public void StartsWithTheBuiltInStatuses_OnFarmFirst()
    {
        var cut = Render<StatusSettings>();

        var rows = cut.FindAll("tbody tr").Select(r => r.QuerySelectorAll("td").Take(2).Select(c => c.TextContent).ToArray()).ToList();

        Assert.Equal(["Active", "On farm"], rows[0]);
        Assert.Equal(["Culled", "Dead", "Sold"], rows.Skip(1).Select(r => r[0]));
        Assert.All(rows.Skip(1), r => Assert.Equal("Off farm", r[1]));
    }

    [Fact]
    public void Add_SavesNameAndOnFarmFlag()
    {
        var cut = Render<StatusSettings>();

        cut.Find("input[placeholder='New status']").Change("  Agisted out ");
        cut.Find("#new-status-on-farm").Change(false);
        cut.Find("button:contains('Add')").Click();

        var added = Db().Statuses.Single(s => s.Name == "Agisted out");
        Assert.False(added.OnFarm);
        Assert.Contains("Added Agisted out.", cut.Markup);
    }

    [Theory]
    [InlineData("sold")]
    [InlineData("SOLD")]
    public void Add_RejectsDuplicatesIgnoringCase(string name)
    {
        var cut = Render<StatusSettings>();

        cut.Find("input[placeholder='New status']").Change(name);
        cut.Find("button:contains('Add')").Click();

        Assert.Equal(4, Db().Statuses.Count());
        Assert.Contains("already in the list", cut.Markup);
    }

    [Fact]
    public void Edit_RenamesAndChangesTheFlag()
    {
        var cut = Render<StatusSettings>();

        Row(cut, "Dead").QuerySelector("button")!.Click(); // Edit
        cut.Find("tbody input:not([type=checkbox])").Change("Deceased");
        cut.Find("tbody input[type=checkbox]").Change(true);
        cut.Find("button:contains('Save')").Click();

        var status = Db().Statuses.Single(s => s.Name == "Deceased");
        Assert.True(status.OnFarm);
    }

    [Fact]
    public void Edit_WontTurnOffTheLastOnFarmStatus()
    {
        var cut = Render<StatusSettings>();

        Row(cut, "Active").QuerySelector("button")!.Click(); // Edit
        cut.Find("tbody input[type=checkbox]").Change(false);
        cut.Find("button:contains('Save')").Click();

        Assert.True(Db().Statuses.Single(s => s.Name == "Active").OnFarm);
        Assert.Contains("at least one on-farm status", cut.Markup);
    }

    [Fact]
    public void Delete_IsOfferedOnlyForUnusedStatuses()
    {
        using (var db = Db())
        {
            db.Animals.Add(new Animal { TagNumber = "S1", Class = AnimalClass.Steer, StatusId = Database.StatusId("Sold") });
            db.SaveChanges();
        }
        var cut = Render<StatusSettings>();

        Assert.Empty(Row(cut, "Sold").QuerySelectorAll("button.text-danger"));
        Row(cut, "Dead").QuerySelector("button.text-danger")!.Click();

        Assert.DoesNotContain(Db().Statuses, s => s.Name == "Dead");
        Assert.Contains(Db().Statuses, s => s.Name == "Sold");
    }

    [Fact]
    public void Delete_WontRemoveTheLastOnFarmStatus()
    {
        var cut = Render<StatusSettings>();

        Row(cut, "Active").QuerySelector("button.text-danger")!.Click();

        Assert.Contains(Db().Statuses, s => s.Name == "Active");
        Assert.Contains("at least one on-farm status", cut.Markup);
    }

    private static AngleSharp.Dom.IElement Row(IRenderedComponent<StatusSettings> cut, string name) =>
        cut.FindAll("tbody tr").Single(r => r.QuerySelector("td")!.TextContent == name);
}
