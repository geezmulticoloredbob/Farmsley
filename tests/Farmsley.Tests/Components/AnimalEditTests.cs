using Bunit;
using Farmsley.Web.Components.Pages.Animals;
using Farmsley.Web.Domain;
using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;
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
        OriginSelect(cut).Change(nameof(AnimalOrigin.OwnerBred));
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
            var calf = new Animal { TagNumber = "C1", Origin = AnimalOrigin.OwnerBred, Class = AnimalClass.Calf, CalfType = CalfType.Steer, StatusId = Database.StatusId("Active") };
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
            db.Animals.Add(new Animal { TagNumber = "A1", Origin = AnimalOrigin.OwnerBred, Class = AnimalClass.Cow, StatusId = Database.StatusId("Active") });
            db.SaveChanges();
        }
        var cut = Render<AnimalEdit>();

        cut.Find("input.form-control").Change(" A1 ");
        OriginSelect(cut).Change(nameof(AnimalOrigin.OwnerBred));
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

    [Fact]
    public void NewAnimal_StartsOnTheFirstOnFarmStatus()
    {
        var cut = Render<AnimalEdit>();

        cut.Find("input.form-control").Change("A1");
        OriginSelect(cut).Change(nameof(AnimalOrigin.OwnerBred));
        cut.Find("form").Submit();

        using var db = Db();
        Assert.Equal("Active", db.Animals.Include(a => a.Status).Single().Status.Name);
    }

    [Fact]
    public void StatusDropdown_MarksOffFarmStatuses()
    {
        var options = Render<AnimalEdit>().Find("label:contains('Status') + select").QuerySelectorAll("option").Select(o => o.TextContent);

        Assert.Equal(["Active", "Culled (off farm)", "Dead (off farm)", "Sold (off farm)"], options);
    }

    [Fact]
    public void Save_WithOffFarmStatus_MovesTheAnimalOutOfItsPaddock()
    {
        int id;
        using (var db = Db())
        {
            var paddock = new Paddock { Name = "North" };
            db.Paddocks.Add(paddock);
            db.SaveChanges();
            var cow = new Animal { TagNumber = "A1", Origin = AnimalOrigin.OwnerBred, Class = AnimalClass.Cow, StatusId = Database.StatusId("Active"), CurrentPaddockId = paddock.Id };
            db.Animals.Add(cow);
            db.SaveChanges();
            id = cow.Id;
        }
        var cut = Render<AnimalEdit>(p => p.Add(x => x.Id, id));

        cut.Find("label:contains('Status') + select").Change(Database.StatusId("Sold").ToString());
        cut.Find("form").Submit();

        using var check = Db();
        var animal = check.Animals.Include(a => a.Status).Single();
        Assert.Equal("Sold", animal.Status.Name);
        Assert.Null(animal.CurrentPaddockId);
        var move = Assert.Single(check.Movements);
        Assert.Null(move.ToPaddockId);
        Assert.Equal("Status changed to Sold", move.Notes);
    }

    [Fact]
    public void Save_ExistingAnimal_KeepsChangedBreedAndDam()
    {
        int id, damId, breedId;
        using (var db = Db())
        {
            var angus = new Breed { Name = "Angus" };
            var wagyu = new Breed { Name = "Wagyu" };
            db.Breeds.AddRange(angus, wagyu);
            var active = Database.StatusId("Active");
            var oldDam = new Animal { TagNumber = "D1", Class = AnimalClass.Cow, StatusId = active };
            var newDam = new Animal { TagNumber = "D2", Class = AnimalClass.Cow, StatusId = active };
            db.Animals.AddRange(oldDam, newDam);
            db.SaveChanges();
            var calf = new Animal { TagNumber = "C1", Origin = AnimalOrigin.OwnerBred, Class = AnimalClass.Heifer, StatusId = active, Breed = angus, DamId = oldDam.Id };
            db.Animals.Add(calf);
            db.SaveChanges();
            (id, damId, breedId) = (calf.Id, newDam.Id, wagyu.Id);
        }
        var cut = Render<AnimalEdit>(p => p.Add(x => x.Id, id));

        cut.Find("label:contains('Breed') + select").Change(breedId.ToString());
        cut.Find("label:contains('Dam') + select").Change(damId.ToString());
        cut.Find("form").Submit();

        var saved = Db().Animals.Single(a => a.Id == id);
        Assert.Equal(breedId, saved.BreedId);
        Assert.Equal(damId, saved.DamId);
    }

    [Fact]
    public void Save_StoresOptionalPurchaseDate()
    {
        var cut = Render<AnimalEdit>();

        cut.Find("input.form-control").Change("P1");
        OriginSelect(cut).Change(nameof(AnimalOrigin.Purchased));
        PurchaseDateInput(cut).Change("2025-03-14");
        cut.Find("form").Submit();

        Assert.Equal(new DateOnly(2025, 3, 14), Db().Animals.Single().PurchaseDate);
    }

    [Fact]
    public void Save_WithoutPurchaseDate_LeavesItEmpty()
    {
        var cut = Render<AnimalEdit>();

        cut.Find("input.form-control").Change("B1");
        OriginSelect(cut).Change(nameof(AnimalOrigin.OwnerBred));
        cut.Find("form").Submit();

        Assert.Null(Db().Animals.Single().PurchaseDate);
    }

    [Theory]
    [InlineData("2024-01-01", "2023-12-31", "can't be before the birth date")]
    [InlineData(null, "2999-01-01", "can't be in the future")]
    public void Save_RejectsImpossiblePurchaseDates(string? born, string purchased, string message)
    {
        var cut = Render<AnimalEdit>();

        cut.Find("input.form-control").Change("P1");
        OriginSelect(cut).Change(nameof(AnimalOrigin.Purchased));
        if (born is not null) cut.Find("label:contains('Birth date') + input").Change(born);
        PurchaseDateInput(cut).Change(purchased);
        cut.Find("form").Submit();

        Assert.Empty(Db().Animals);
        Assert.Contains(message, cut.Markup);
    }

    [Fact]
    public void Save_WithoutAnOrigin_IsRefused()
    {
        var cut = Render<AnimalEdit>();

        cut.Find("input.form-control").Change("A1");
        cut.Find("form").Submit();

        Assert.Empty(Db().Animals);
        Assert.Contains("Choose an origin", cut.Markup);
    }

    [Fact]
    public void OriginDropdown_OffersPurchasedAndOwnerBred_WithNeitherChosen()
    {
        var cut = Render<AnimalEdit>();

        Assert.Equal(["Choose…", "Purchased", "Owner Bred"], OriginSelect(cut).QuerySelectorAll("option").Select(o => o.TextContent));
        Assert.True(string.IsNullOrEmpty(OriginSelect(cut).GetAttribute("value")));
    }

    [Fact]
    public void PurchaseDate_IsOnlyForPurchasedAnimals()
    {
        var cut = Render<AnimalEdit>();
        Assert.DoesNotContain("Purchase date", cut.Markup);

        cut.Find("input.form-control").Change("A1");
        OriginSelect(cut).Change(nameof(AnimalOrigin.Purchased));
        PurchaseDateInput(cut).Change("2025-03-14");
        OriginSelect(cut).Change(nameof(AnimalOrigin.OwnerBred));
        Assert.DoesNotContain("Purchase date", cut.Markup);
        cut.Find("form").Submit();

        var saved = Db().Animals.Single();
        Assert.Equal(AnimalOrigin.OwnerBred, saved.Origin);
        Assert.Null(saved.PurchaseDate);
    }

    [Fact]
    public void PregnantTickBox_AppearsOnlyForCowsAndHeifers()
    {
        var cut = Render<AnimalEdit>();

        foreach (var (animalClass, shown) in new[] { (AnimalClass.Cow, true), (AnimalClass.Heifer, true), (AnimalClass.Bull, false), (AnimalClass.Steer, false), (AnimalClass.Calf, false) })
        {
            ClassSelect(cut).Change(animalClass.ToString());
            Assert.Equal(shown, cut.FindAll("#is-pregnant").Count == 1);
        }
    }

    [Fact]
    public void Save_PregnantHeifer_StoresTheTick()
    {
        var cut = Render<AnimalEdit>();

        cut.Find("input.form-control").Change("H1");
        OriginSelect(cut).Change(nameof(AnimalOrigin.OwnerBred));
        ClassSelect(cut).Change(nameof(AnimalClass.Heifer));
        cut.Find("#is-pregnant").Change(true);
        cut.Find("form").Submit();

        Assert.True(Db().Animals.Single().IsPregnant);
    }

    [Fact]
    public void Save_ClearsPregnancyWhenNoLongerACowOrHeifer()
    {
        int id;
        using (var db = Db())
        {
            var cow = new Animal { TagNumber = "A1", Origin = AnimalOrigin.OwnerBred, Class = AnimalClass.Cow, IsPregnant = true, StatusId = Database.StatusId("Active") };
            db.Animals.Add(cow);
            db.SaveChanges();
            id = cow.Id;
        }
        var cut = Render<AnimalEdit>(p => p.Add(x => x.Id, id));

        ClassSelect(cut).Change(nameof(AnimalClass.Steer));
        cut.Find("form").Submit();

        Assert.False(Db().Animals.Single().IsPregnant);
    }

    private static AngleSharp.Dom.IElement PurchaseDateInput(IRenderedComponent<AnimalEdit> cut) =>
        cut.Find("label:contains('Purchase date') + input");

    private static AngleSharp.Dom.IElement OriginSelect(IRenderedComponent<AnimalEdit> cut) =>
        cut.Find("label:contains('Origin') + select");

    private static AngleSharp.Dom.IElement ClassSelect(IRenderedComponent<AnimalEdit> cut) =>
        cut.Find("label:contains('Class') + select");
}
