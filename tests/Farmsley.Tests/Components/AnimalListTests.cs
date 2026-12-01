using Bunit;
using Farmsley.Web.Components.Pages.Animals;
using Farmsley.Web.Domain;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Farmsley.Tests.Components;

public class AnimalListTests : ComponentTestBase
{
    private readonly int angusId;
    private readonly int northId;

    // A1 pregnant Angus cow in North · G1 agisted cow · H1 heifer calf in North · S1 sold steer, Angus · B1 bull, no breed
    public AnimalListTests()
    {
        // The page always lives at /animals; start the fake browser there.
        Services.GetRequiredService<NavigationManager>().NavigateTo("animals");

        using var db = Db();
        db.Statuses.Add(new AnimalStatus { Name = "Agisted", OnFarm = true });
        var angus = new Breed { Name = "Angus" };
        var north = new Paddock { Name = "North" };
        db.AddRange(angus, north);
        db.SaveChanges();
        (angusId, northId) = (angus.Id, north.Id);

        var active = Database.StatusId("Active");
        db.Animals.AddRange(
            new Animal { TagNumber = "A1", Class = AnimalClass.Cow, IsPregnant = true, BreedId = angus.Id, CurrentPaddockId = north.Id, StatusId = active },
            new Animal { TagNumber = "G1", Class = AnimalClass.Cow, StatusId = Database.StatusId("Agisted") },
            new Animal { TagNumber = "H1", Class = AnimalClass.Calf, CalfType = CalfType.Heifer, CurrentPaddockId = north.Id, StatusId = active },
            new Animal { TagNumber = "S1", Class = AnimalClass.Steer, BreedId = angus.Id, StatusId = Database.StatusId("Sold") },
            new Animal { TagNumber = "B1", Class = AnimalClass.Bull, StatusId = active });
        db.SaveChanges();
    }

    [Fact]
    public void ShowsOnFarmAnimalsByDefault()
    {
        Assert.Equal(["A1", "B1", "G1", "H1"], Tags(Render<AnimalList>()));
    }

    [Theory]
    [InlineData("off-farm", new[] { "S1" })]
    [InlineData("all", new[] { "A1", "B1", "G1", "H1", "S1" })]
    public void Filter_ByOnOrOffFarm(string filter, string[] expected)
    {
        var cut = Render<AnimalList>();

        Select(cut, "Status").Change(filter);

        Assert.Equal(expected, Tags(cut));
    }

    [Fact]
    public void Filter_BySingleStatus()
    {
        var cut = Render<AnimalList>();

        Select(cut, "Status").Change(Database.StatusId("Agisted").ToString());

        Assert.Equal(["G1"], Tags(cut));
    }

    [Theory]
    [InlineData("Cow", new[] { "A1", "G1" })]
    [InlineData("Calf", new[] { "H1" })]
    [InlineData("Calf:Heifer", new[] { "H1" })]
    [InlineData("Calf:Steer", new string[0])]
    public void Filter_ByClassOrCalfType(string filter, string[] expected)
    {
        var cut = Render<AnimalList>();

        Select(cut, "Class").Change(filter);

        Assert.Equal(expected, Tags(cut));
    }

    [Fact]
    public void Filter_ByBreed_OrNoBreed()
    {
        var cut = Render<AnimalList>();

        Select(cut, "Breed").Change(angusId.ToString());
        Assert.Equal(["A1"], Tags(cut));

        Select(cut, "Breed").Change("none");
        Assert.Equal(["B1", "G1", "H1"], Tags(cut));
    }

    [Fact]
    public void Filter_ByPaddock_OrNoPaddock()
    {
        var cut = Render<AnimalList>();

        Select(cut, "Paddock").Change(northId.ToString());
        Assert.Equal(["A1", "H1"], Tags(cut));

        Select(cut, "Paddock").Change("none");
        Assert.Equal(["B1", "G1"], Tags(cut));
    }

    [Fact]
    public void Filter_PregnantOnly()
    {
        var cut = Render<AnimalList>();

        cut.Find("#pregnant-only").Change(true);

        Assert.Equal(["A1"], Tags(cut));
    }

    [Fact]
    public void Filters_Combine()
    {
        var cut = Render<AnimalList>();

        Select(cut, "Status").Change("all");
        Select(cut, "Breed").Change(angusId.ToString());
        Select(cut, "Class").Change("Steer");

        Assert.Equal(["S1"], Tags(cut));
    }

    [Fact]
    public void Filters_AreKeptInTheAddress()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        var cut = Render<AnimalList>();

        Select(cut, "Class").Change("Cow");
        cut.Find("#pregnant-only").Change(true);

        Assert.EndsWith("/animals?class=Cow&pregnant=true", nav.Uri);
    }

    [Fact]
    public void Filters_AreReadFromTheAddress()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo($"animals?status=all&paddock=none&q=s");

        Assert.Equal(["S1"], Tags(Render<AnimalList>()));
    }

    [Fact]
    public void ClearFilters_GoesBackToTheDefaultView()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        var cut = Render<AnimalList>();
        Assert.Empty(cut.FindAll("button:contains('Clear filters')"));

        Select(cut, "Class").Change("Bull");
        cut.Find("button:contains('Clear filters')").Click();

        Assert.Equal(["A1", "B1", "G1", "H1"], Tags(cut));
        Assert.EndsWith("/animals", nav.Uri);
    }

    [Fact]
    public void Count_IsWrittenAsWords()
    {
        var cut = Render<AnimalList>();
        Assert.Contains("4 animals", cut.Markup);

        cut.Find("#pregnant-only").Change(true);
        Assert.Contains("1 animal<", cut.Markup);
    }

    [Fact]
    public void PregnantAnimals_AreBadged()
    {
        var rows = Render<AnimalList>().FindAll("tbody tr");

        Assert.Contains("Pregnant", rows.Single(r => r.TextContent.Contains("A1")).TextContent);
        Assert.DoesNotContain("Pregnant", rows.Single(r => r.TextContent.Contains("G1")).TextContent);
    }

    private static AngleSharp.Dom.IElement Select(IRenderedComponent<AnimalList> cut, string label) =>
        cut.Find($"select[aria-label={label}]");

    private static IEnumerable<string> Tags(IRenderedComponent<AnimalList> cut) =>
        cut.FindAll("tbody tr td:first-child").Select(td => td.TextContent);
}
