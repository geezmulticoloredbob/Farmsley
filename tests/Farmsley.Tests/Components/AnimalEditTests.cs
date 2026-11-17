using Bunit;
using Farmsley.Web.Components.Pages.Animals;
using Farmsley.Web.Domain;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Farmsley.Tests.Components;

public class AnimalEditTests : ComponentTestBase
{
    [Fact]
    public void CalfTypePicker_AppearsOnlyForCalves()
    {
        var cut = Render<AnimalEdit>();
        Assert.DoesNotContain("Calf type", cut.Markup);

        ClassSelect(cut).Change(nameof(AnimalClass.Calf));
        Assert.Contains("Calf type", cut.Markup);

        ClassSelect(cut).Change(nameof(AnimalClass.Cow));
        Assert.DoesNotContain("Calf type", cut.Markup);
    }

    [Fact]
    public void Save_NewCalf_StoresCalfTypeAndOpensTheAnimal()
    {
        var cut = Render<AnimalEdit>();

        cut.Find("input.form-control").Change("C100");
        ClassSelect(cut).Change(nameof(AnimalClass.Calf));
        cut.Find("label:contains('Calf type') + select").Change(nameof(CalfType.Heifer));
        cut.Find("form").Submit();

        var animal = Db().Animals.Single();
        Assert.Equal("C100", animal.TagNumber);
        Assert.Equal(CalfType.Heifer, animal.CalfType);
        Assert.EndsWith($"animals/{animal.Id}", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void Save_ClearsCalfTypeWhenAnimalIsNoLongerACalf()
    {
        int id;
        using (var db = Db())
        {
            var calf = new Animal { TagNumber = "C1", Class = AnimalClass.Calf, CalfType = CalfType.Steer };
            db.Animals.Add(calf);
            db.SaveChanges();
            id = calf.Id;
        }
        var cut = Render<AnimalEdit>(p => p.Add(x => x.Id, id));

        ClassSelect(cut).Change(nameof(AnimalClass.Steer));
        cut.Find("form").Submit();

        var animal = Db().Animals.Single();
        Assert.Equal(AnimalClass.Steer, animal.Class);
        Assert.Null(animal.CalfType);
    }

    [Fact]
    public void Save_RejectsDuplicateTags()
    {
        using (var db = Db())
        {
            db.Animals.Add(new Animal { TagNumber = "A1", Class = AnimalClass.Cow });
            db.SaveChanges();
        }
        var cut = Render<AnimalEdit>();

        cut.Find("input.form-control").Change(" A1 ");
        cut.Find("form").Submit();

        Assert.Single(Db().Animals);
        Assert.Contains("Tag A1 is already in use.", cut.Markup);
    }

    [Fact]
    public void BreedDropdown_ListsBreedsAlphabetically()
    {
        using (var db = Db())
        {
            db.Breeds.AddRange(new Breed { Name = "Wagyu" }, new Breed { Name = "Angus" });
            db.SaveChanges();
        }
        var cut = Render<AnimalEdit>();

        var options = cut.Find("label:contains('Breed') + select").QuerySelectorAll("option").Select(o => o.TextContent);

        Assert.Equal(["Not recorded", "Angus", "Wagyu"], options);
    }

    [Fact]
    public void AddBreedHint_IsShownToAdminsOnly()
    {
        Assert.DoesNotContain("Missing a breed?", Render<AnimalEdit>().Markup);

        SignInAsAdmin();
        Assert.Contains("Missing a breed?", Render<AnimalEdit>().Markup);
    }

    private static AngleSharp.Dom.IElement ClassSelect(IRenderedComponent<AnimalEdit> cut) =>
        cut.Find("label:contains('Class') + select");
}
