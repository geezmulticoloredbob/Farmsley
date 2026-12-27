using Farmsley.Web.Domain;
using Farmsley.Web.Services.Offline;

namespace Farmsley.Tests.Services;

public class OfflineHerdTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 23);
    private static readonly DateTime Now = new(2026, 12, 23, 1, 30, 0, DateTimeKind.Utc);

    private readonly TestDatabase database = new();
    private readonly OfflineHerd offline;

    public OfflineHerdTests() => offline = new OfflineHerd(database.Factory);

    public void Dispose() => database.Dispose();

    [Fact]
    public async Task Copy_HasWhatTheOfflinePagesNeedForEachAnimal()
    {
        var offlineId = Guid.NewGuid();
        int damId, paddockId, breedId;
        using (var db = database.CreateContext())
        {
            var paddock = new Paddock { Name = "Creek" };
            var breed = new Breed { Name = "Angus" };
            var dam = new Animal { TagNumber = "C1", Class = AnimalClass.Cow, StatusId = database.StatusId("Active"), IsPregnant = true };
            db.AddRange(paddock, breed, dam);
            db.SaveChanges();
            (damId, paddockId, breedId) = (dam.Id, paddock.Id, breed.Id);
            db.Animals.Add(new Animal
            {
                TagNumber = "K7", Name = "Daisy", Class = AnimalClass.Calf, CalfType = CalfType.Heifer, BreedId = breedId,
                BirthDate = new DateOnly(2026, 9, 1), StatusId = database.StatusId("Active"), CurrentPaddockId = paddockId,
                DamId = damId, Notes = "Bottle fed", OfflineId = offlineId,
                Origin = AnimalOrigin.Purchased, PurchaseDate = new DateOnly(2026, 10, 2),
            });
            db.SaveChanges();
        }

        var copy = await offline.GetAsync(Today, Now);

        Assert.Equal([null, offlineId], copy.Animals.Select(a => a.OfflineId));
        Assert.Equal(Now, copy.CopiedAt);
        Assert.Equal(Today, copy.Today);
        Assert.Equal(["C1", "K7"], copy.Animals.Select(a => a.Tag));
        var calf = copy.Animals[1];
        Assert.Equal("Daisy", calf.Name);
        Assert.Equal("Calf", calf.Class);
        Assert.Equal("Heifer", calf.CalfType);
        Assert.Equal(breedId, calf.BreedId);
        Assert.Equal(new DateOnly(2026, 9, 1), calf.BirthDate);
        Assert.Equal(database.StatusId("Active"), calf.StatusId);
        Assert.Equal(paddockId, calf.PaddockId);
        Assert.Equal(damId, calf.DamId);
        Assert.Null(calf.SireId);
        Assert.Equal("Bottle fed", calf.Notes);
        Assert.Equal(("Purchased", new DateOnly(2026, 10, 2)), (calf.Origin, calf.PurchaseDate));
        Assert.Null(copy.Animals[0].Origin);
        Assert.Null(calf.WithholdingUntil);
        Assert.True(copy.Animals[0].IsPregnant);
        Assert.Null(copy.Animals[0].CalfType);
        Assert.Equal([new OfflineItem(paddockId, "Creek")], copy.Paddocks);
        Assert.Equal([new OfflineItem(breedId, "Angus")], copy.Breeds);
    }

    [Fact]
    public async Task Copy_IncludesAnimalsThatAreNoLongerOnTheFarm_SoTheirTagsAreKnown()
    {
        AddAnimal("S1", "Sold");
        AddAnimal("A1", "Active");

        var copy = await offline.GetAsync(Today, Now);

        Assert.Equal(["A1", "S1"], copy.Animals.Select(a => a.Tag));
        var sold = copy.Statuses.Single(s => s.Name == "Sold");
        Assert.False(sold.OnFarm);
        Assert.True(copy.Statuses.Single(s => s.Name == "Active").OnFarm);
        Assert.Equal(sold.Id, copy.Animals.Single(a => a.Tag == "S1").StatusId);
    }

    [Fact]
    public async Task Withholding_IsTheLatestEndDate_OfTreatmentsStillRunning()
    {
        var animal = AddAnimal("A1", "Active");
        using (var db = database.CreateContext())
        {
            db.HealthRecords.AddRange(
                Treatment(animal.Id, Today.AddDays(-5), 30),   // clear on 18 Jan
                Treatment(animal.Id, Today.AddDays(-1), 14),   // clear on 5 Jan
                Treatment(animal.Id, Today.AddDays(-100), 200)); // clear on 30 Jun, the latest
            db.SaveChanges();
        }

        var copy = await offline.GetAsync(Today, Now);

        Assert.Equal(Today.AddDays(100), Assert.Single(copy.Animals).WithholdingUntil);
    }

    [Fact]
    public async Task Withholding_IsNull_OnceItHasEnded_OrWhenThereWasNone()
    {
        var ended = AddAnimal("E1", "Active");
        var endsToday = AddAnimal("E2", "Active");
        var noWithholding = AddAnimal("N1", "Active");
        using (var db = database.CreateContext())
        {
            db.HealthRecords.AddRange(
                Treatment(ended.Id, Today.AddDays(-40), 21),
                Treatment(endsToday.Id, Today.AddDays(-7), 7),
                Treatment(noWithholding.Id, Today, 0));
            db.SaveChanges();
        }

        var copy = await offline.GetAsync(Today, Now);

        Assert.All(copy.Animals, a => Assert.Null(a.WithholdingUntil));
    }

    [Fact]
    public async Task Copy_OfAnEmptyFarm_StillHasTheStatuses()
    {
        var copy = await offline.GetAsync(Today, Now);

        Assert.Empty(copy.Animals);
        Assert.Empty(copy.Paddocks);
        Assert.Contains(copy.Statuses, s => s.Name == "Active");
    }

    private Animal AddAnimal(string tag, string status)
    {
        var statusId = database.StatusId(status);
        using var db = database.CreateContext();
        var animal = new Animal { TagNumber = tag, Class = AnimalClass.Cow, StatusId = statusId };
        db.Animals.Add(animal);
        db.SaveChanges();
        return animal;
    }

    private static HealthRecord Treatment(int animalId, DateOnly date, int withholdingDays) => new()
    {
        AnimalId = animalId,
        Date = date,
        Type = HealthRecordType.Treatment,
        Product = "Product",
        WithholdingDays = withholdingDays,
    };
}
