using Bunit;
using Farmsley.Web.Components.Pages.Animals;
using Farmsley.Web.Domain;

namespace Farmsley.Tests.Components;

public class AnimalListTests : ComponentTestBase
{
    public AnimalListTests()
    {
        using var db = Db();
        db.Statuses.Add(new AnimalStatus { Name = "Agisted", OnFarm = true });
        db.SaveChanges();
        db.Animals.AddRange(
            new Animal { TagNumber = "A1", Class = AnimalClass.Cow, IsPregnant = true, StatusId = Database.StatusId("Active") },
            new Animal { TagNumber = "G1", Class = AnimalClass.Cow, StatusId = Database.StatusId("Agisted") },
            new Animal { TagNumber = "S1", Class = AnimalClass.Steer, StatusId = Database.StatusId("Sold") });
        db.SaveChanges();
    }

    [Fact]
    public void ShowsOnFarmAnimalsByDefault()
    {
        Assert.Equal(["A1", "G1"], Tags(Render<AnimalList>()));
    }

    [Theory]
    [InlineData("off-farm", new[] { "S1" })]
    [InlineData("", new[] { "A1", "G1", "S1" })]
    public void Filter_ByOnOrOffFarm(string filter, string[] expected)
    {
        var cut = Render<AnimalList>();

        cut.Find("select").Change(filter);

        Assert.Equal(expected, Tags(cut));
    }

    [Fact]
    public void Filter_BySingleStatus()
    {
        var cut = Render<AnimalList>();

        cut.Find("select").Change(Database.StatusId("Agisted").ToString());

        Assert.Equal(["G1"], Tags(cut));
    }

    [Fact]
    public void PregnantAnimals_AreBadged()
    {
        var rows = Render<AnimalList>().FindAll("tbody tr");

        Assert.Contains("Pregnant", rows.Single(r => r.TextContent.Contains("A1")).TextContent);
        Assert.DoesNotContain("Pregnant", rows.Single(r => r.TextContent.Contains("G1")).TextContent);
    }

    private static IEnumerable<string> Tags(IRenderedComponent<AnimalList> cut) =>
        cut.FindAll("tbody tr td:first-child").Select(td => td.TextContent);
}
