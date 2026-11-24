using Farmsley.Web.Domain;
using Farmsley.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace Farmsley.Tests.Services;

public class HerdServiceTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 11, 17);

    private readonly TestDatabase database = new();
    private readonly HerdService herd;

    public HerdServiceTests() => herd = new HerdService(database.Factory);

    public void Dispose() => database.Dispose();

    [Fact]
    public async Task MoveAsync_MovesAnimalsAndLogsEachMovement()
    {
        var (north, south) = AddPaddocks();
        var a = AddAnimal("A1", north.Id);
        var b = AddAnimal("A2", north.Id);

        await herd.MoveAsync([a.Id, b.Id], south.Id, Today, "Rotation");

        using var db = database.CreateContext();
        Assert.All(db.Animals, x => Assert.Equal(south.Id, x.CurrentPaddockId));
        var moves = db.Movements.ToList();
        Assert.Equal(2, moves.Count);
        Assert.All(moves, m =>
        {
            Assert.Equal(north.Id, m.FromPaddockId);
            Assert.Equal(south.Id, m.ToPaddockId);
            Assert.Equal(Today, m.Date);
            Assert.Equal("Rotation", m.Notes);
        });
    }

    [Fact]
    public async Task MoveAsync_SkipsAnimalsAlreadyInTheTargetPaddock()
    {
        var (north, south) = AddPaddocks();
        var a = AddAnimal("A1", north.Id);
        var b = AddAnimal("A2", south.Id);

        await herd.MoveAsync([a.Id, b.Id], south.Id, Today, null);

        using var db = database.CreateContext();
        var move = Assert.Single(db.Movements);
        Assert.Equal(a.Id, move.AnimalId);
    }

    [Fact]
    public async Task MoveAsync_WithNoPaddock_MovesOffFarm()
    {
        var (north, _) = AddPaddocks();
        var a = AddAnimal("A1", north.Id);

        await herd.MoveAsync([a.Id], null, Today, null);

        using var db = database.CreateContext();
        Assert.Null(db.Animals.Single().CurrentPaddockId);
        Assert.Null(db.Movements.Single().ToPaddockId);
    }

    [Fact]
    public async Task GetAnimalsInWithholding_ReturnsActiveAnimalsWithLatestClearDate()
    {
        var treated = AddAnimal("T1");
        var cleared = AddAnimal("C1");
        var sold = AddAnimal("S1", status: "Sold");
        var soonest = AddAnimal("T2");
        using (var db = database.CreateContext())
        {
            db.HealthRecords.AddRange(
                Treatment(treated.Id, Today.AddDays(-5), withholdingDays: 14),
                Treatment(treated.Id, Today.AddDays(-1), withholdingDays: 30),
                Treatment(cleared.Id, Today.AddDays(-40), withholdingDays: 28),
                Treatment(sold.Id, Today, withholdingDays: 28),
                Treatment(soonest.Id, Today, withholdingDays: 3));
            db.SaveChanges();
        }

        var result = await herd.GetAnimalsInWithholdingAsync(Today);

        Assert.Equal(["T2", "T1"], result.Select(r => r.Animal.TagNumber));
        Assert.Equal(Today.AddDays(29), result.Single(r => r.Animal.TagNumber == "T1").Until);
    }

    private (Paddock North, Paddock South) AddPaddocks()
    {
        using var db = database.CreateContext();
        var north = new Paddock { Name = "North" };
        var south = new Paddock { Name = "South" };
        db.Paddocks.AddRange(north, south);
        db.SaveChanges();
        return (north, south);
    }

    [Fact]
    public async Task GetAnimalsInWithholding_FollowsTheOnFarmFlagNotTheStatusName()
    {
        using (var db = database.CreateContext())
        {
            db.Statuses.AddRange(new AnimalStatus { Name = "Agisted", OnFarm = true }, new AnimalStatus { Name = "Lent out", OnFarm = false });
            db.SaveChanges();
        }
        var agisted = AddAnimal("A1", status: "Agisted");
        var lent = AddAnimal("L1", status: "Lent out");
        using (var db = database.CreateContext())
        {
            db.HealthRecords.AddRange(Treatment(agisted.Id, Today, 10), Treatment(lent.Id, Today, 10));
            db.SaveChanges();
        }

        var result = await herd.GetAnimalsInWithholdingAsync(Today);

        Assert.Equal(["A1"], result.Select(r => r.Animal.TagNumber));
    }

    private Animal AddAnimal(string tag, int? paddockId = null, string status = "Active")
    {
        var statusId = database.StatusId(status);
        using var db = database.CreateContext();
        var animal = new Animal { TagNumber = tag, Class = AnimalClass.Cow, CurrentPaddockId = paddockId, StatusId = statusId };
        db.Animals.Add(animal);
        db.SaveChanges();
        return animal;
    }

    private static HealthRecord Treatment(int animalId, DateOnly date, int withholdingDays) => new()
    {
        AnimalId = animalId,
        Date = date,
        Type = HealthRecordType.Treatment,
        Product = "Test product",
        WithholdingDays = withholdingDays
    };
}
