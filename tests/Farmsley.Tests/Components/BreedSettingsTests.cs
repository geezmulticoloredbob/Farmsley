using Bunit;
using Farmsley.Web.Components.Pages.Admin;
using Farmsley.Web.Domain;

namespace Farmsley.Tests.Components;

public class BreedSettingsTests : ComponentTestBase
{
    [Fact]
    public void Add_SavesTheBreedAndListsIt()
    {
        var cut = Render<BreedSettings>();

        cut.Find("input[placeholder='New breed']").Change("  Angus ");
        cut.Find("button:contains('Add')").Click();

        Assert.Equal(["Angus"], Db().Breeds.Select(b => b.Name));
        Assert.Contains("Added Angus.", cut.Markup);
        Assert.Contains("<td>Angus</td>", cut.Markup);
    }

    [Theory]
    [InlineData("angus")]
    [InlineData("ANGUS")]
    public void Add_RejectsDuplicatesIgnoringCase(string name)
    {
        AddBreed("Angus");
        var cut = Render<BreedSettings>();

        cut.Find("input[placeholder='New breed']").Change(name);
        cut.Find("button:contains('Add')").Click();

        Assert.Single(Db().Breeds);
        Assert.Contains("already in the list", cut.Markup);
    }

    [Fact]
    public void Add_RejectsBlankNames()
    {
        var cut = Render<BreedSettings>();

        cut.Find("input[placeholder='New breed']").Change("   ");
        cut.Find("button:contains('Add')").Click();

        Assert.Empty(Db().Breeds);
        Assert.Contains("Enter a breed name.", cut.Markup);
    }

    [Fact]
    public void Rename_UpdatesTheBreedForEveryAnimal()
    {
        var breed = AddBreed("Angis");
        AddAnimal("A1", breed.Id);
        var cut = Render<BreedSettings>();

        cut.Find("button:contains('Rename')").Click();
        cut.Find("tbody input").Change("Angus");
        cut.Find("button:contains('Save')").Click();

        using var db = Db();
        Assert.Equal("Angus", db.Breeds.Single().Name);
        Assert.Equal(breed.Id, db.Animals.Single().BreedId);
        Assert.Contains("<td>Angus</td>", cut.Markup);
    }

    [Fact]
    public void Delete_IsOfferedOnlyForUnusedBreeds()
    {
        var used = AddBreed("Angus");
        AddBreed("Wagyu");
        AddAnimal("A1", used.Id);
        var cut = Render<BreedSettings>();

        var deleteButtons = cut.FindAll("button:contains('Delete')");
        var row = Assert.Single(deleteButtons).Closest("tr")!;
        Assert.Contains("Wagyu", row.TextContent);

        deleteButtons[0].Click();

        Assert.Equal(["Angus"], Db().Breeds.Select(b => b.Name));
    }

    private Breed AddBreed(string name)
    {
        using var db = Db();
        var breed = new Breed { Name = name };
        db.Breeds.Add(breed);
        db.SaveChanges();
        return breed;
    }

    private void AddAnimal(string tag, int breedId)
    {
        using var db = Db();
        db.Animals.Add(new Animal { TagNumber = tag, Class = AnimalClass.Cow, BreedId = breedId, StatusId = Database.StatusId("Active") });
        db.SaveChanges();
    }
}
