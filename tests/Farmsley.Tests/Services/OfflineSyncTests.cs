using Farmsley.Web.Domain;
using Farmsley.Web.Services.Offline;
using Microsoft.EntityFrameworkCore;

namespace Farmsley.Tests.Services;

public class OfflineSyncTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 24);
    private static readonly DateTime Morning = new(2026, 12, 24, 0, 30, 0, DateTimeKind.Utc);

    private readonly TestDatabase database = new();
    private readonly OfflineSync sync;

    public OfflineSyncTests() => sync = new OfflineSync(database.Factory);

    public void Dispose() => database.Dispose();

    // ---- New animals ----

    [Fact]
    public async Task NewAnimal_IsAdded_InItsPaddock_WithAnAddedToHerdMove()
    {
        var creek = AddPaddock("Creek");
        var entry = NewAnimal("K9", paddockId: creek) with { Name = " Daisy ", Class = "calf", CalfType = "Heifer" };

        var result = Single(await sync.SyncAsync(Batch(animals: [entry]), Today));

        Assert.Equal(("animal", OfflineSyncResult.Accepted), (result.Kind, result.Outcome));
        using var db = database.CreateContext();
        var animal = db.Animals.Single();
        Assert.Equal(result.Id, animal.Id);
        Assert.Equal(entry.OfflineId, animal.OfflineId);
        Assert.Equal("Daisy", animal.Name);
        Assert.Equal((AnimalClass.Calf, CalfType.Heifer), (animal.Class, animal.CalfType));
        Assert.Equal(creek, animal.CurrentPaddockId);
        var move = db.Movements.Single();
        Assert.Equal((null, creek, Today, "Added to herd"), (move.FromPaddockId, move.ToPaddockId, move.Date, move.Notes));
    }

    [Fact]
    public async Task NewAnimal_WithATagAlreadyInUse_IsRejected_AndNothingIsAdded()
    {
        AddAnimal("K9");

        var result = Single(await sync.SyncAsync(Batch(animals: [NewAnimal(" K9 ")]), Today));

        Assert.Equal(OfflineSyncResult.Rejected, result.Outcome);
        Assert.Equal("Tag K9 is already in use.", result.Message);
        using var db = database.CreateContext();
        Assert.Single(db.Animals);
    }

    [Fact]
    public async Task NewAnimal_SentTwice_IsOnlyAddedOnce()
    {
        var entry = NewAnimal("K9");
        var first = Single(await sync.SyncAsync(Batch(animals: [entry]), Today));

        var second = Single(await sync.SyncAsync(Batch(animals: [entry]), Today));

        Assert.Equal(OfflineSyncResult.Duplicate, second.Outcome);
        Assert.Equal(first.Id, second.Id);
        using var db = database.CreateContext();
        Assert.Single(db.Animals);
    }

    [Theory]
    [InlineData("", "It has no tag number.")]
    [InlineData("Unicorn", "\"Unicorn\" isn't a class.")]
    public async Task NewAnimal_ThatIsIncomplete_IsRejected(string tagOrClass, string reason)
    {
        var entry = tagOrClass == "" ? NewAnimal("") : NewAnimal("K9") with { Class = tagOrClass };

        var result = Single(await sync.SyncAsync(Batch(animals: [entry]), Today));

        Assert.Equal((OfflineSyncResult.Rejected, reason), (result.Outcome, result.Message));
    }

    [Fact]
    public async Task NewAnimal_ThatHasLeftTheFarm_IsNotPutInAPaddock()
    {
        var creek = AddPaddock("Creek");

        await sync.SyncAsync(Batch(animals: [NewAnimal("K9", paddockId: creek) with { StatusId = database.StatusId("Sold") }]), Today);

        using var db = database.CreateContext();
        Assert.Null(db.Animals.Single().CurrentPaddockId);
        Assert.Empty(db.Movements);
    }

    [Fact]
    public async Task NewAnimal_StoresThePhoneTimeAsUtc()
    {
        var perthTime = new DateTimeOffset(2026, 12, 24, 8, 30, 0, TimeSpan.FromHours(8)).LocalDateTime; // as System.Text.Json reads "+08:00"

        await sync.SyncAsync(Batch(animals: [NewAnimal("K9") with { RecordedAt = perthTime }]), Today);

        using var db = database.CreateContext();
        Assert.Equal(Morning, db.Animals.Single().CreatedAt);
    }

    // ---- Treatments ----

    [Fact]
    public async Task Treatment_IsAdded_ForAnAnimalTheServerKnows()
    {
        var cow = AddAnimal("C1");
        var entry = Treatment(cow) with { WithholdingDays = 28 };

        var result = Single(await sync.SyncAsync(Batch(treatments: [entry]), Today));

        Assert.Equal(("treatment", OfflineSyncResult.Accepted), (result.Kind, result.Outcome));
        using var db = database.CreateContext();
        var record = db.HealthRecords.Single();
        Assert.Equal((cow, HealthRecordType.Drench, "Ivomec", 28, entry.OfflineId),
            (record.AnimalId, record.Type, record.Product, record.WithholdingDays, record.OfflineId));
    }

    [Fact]
    public async Task Treatment_ForAnAnimalAddedOffline_InTheSameBatch_FindsIt()
    {
        var calf = NewAnimal("K9");

        var results = (await sync.SyncAsync(Batch(animals: [calf], treatments: [Treatment(null) with { AnimalOfflineId = calf.OfflineId }]), Today)).Results;

        Assert.All(results, r => Assert.Equal(OfflineSyncResult.Accepted, r.Outcome));
        using var db = database.CreateContext();
        Assert.Equal(results[0].Id, db.HealthRecords.Single().AnimalId);
    }

    [Fact]
    public async Task Treatment_ForAnAnimalAddedInAnEarlierSync_FindsIt()
    {
        var calf = NewAnimal("K9");
        await sync.SyncAsync(Batch(animals: [calf]), Today);

        var result = Single(await sync.SyncAsync(Batch(treatments: [Treatment(null) with { AnimalOfflineId = calf.OfflineId }]), Today));

        Assert.Equal(OfflineSyncResult.Accepted, result.Outcome);
    }

    [Fact]
    public async Task Treatment_ForANewAnimalThatWasRejected_IsRejected_ButTheRestOfTheBatchIsSaved()
    {
        AddAnimal("K9");
        var cow = AddAnimal("C1");
        var clash = NewAnimal("K9");

        var results = (await sync.SyncAsync(Batch(
            animals: [clash],
            treatments: [Treatment(null) with { AnimalOfflineId = clash.OfflineId }, Treatment(cow)]), Today)).Results;

        Assert.Equal([OfflineSyncResult.Rejected, OfflineSyncResult.Rejected, OfflineSyncResult.Accepted], results.Select(r => r.Outcome));
        Assert.Contains("new animal that hasn't been added", results[1].Message);
        using var db = database.CreateContext();
        Assert.Equal(cow, db.HealthRecords.Single().AnimalId);
    }

    [Fact]
    public async Task Treatment_SentTwice_IsOnlyAddedOnce()
    {
        var entry = Treatment(AddAnimal("C1"));
        await sync.SyncAsync(Batch(treatments: [entry]), Today);

        var second = Single(await sync.SyncAsync(Batch(treatments: [entry]), Today));

        Assert.Equal(OfflineSyncResult.Duplicate, second.Outcome);
        using var db = database.CreateContext();
        Assert.Single(db.HealthRecords);
    }

    [Theory]
    [InlineData("future")]
    [InlineData("no product")]
    [InlineData("bad type")]
    [InlineData("withholding")]
    [InlineData("unknown animal")]
    [InlineData("no animal")]
    [InlineData("no offline id")]
    public async Task Treatment_ThatDoesNotMakeSense_IsRejected(string problem)
    {
        var cow = AddAnimal("C1");
        var entry = problem switch
        {
            "future" => Treatment(cow) with { Date = Today.AddDays(1) },
            "no product" => Treatment(cow) with { Product = "  " },
            "bad type" => Treatment(cow) with { Type = "Haircut" },
            "withholding" => Treatment(cow) with { WithholdingDays = -1 },
            "unknown animal" => Treatment(cow + 100),
            "no animal" => Treatment(null),
            _ => Treatment(cow) with { OfflineId = Guid.Empty },
        };

        var result = Single(await sync.SyncAsync(Batch(treatments: [entry]), Today));

        Assert.Equal(OfflineSyncResult.Rejected, result.Outcome);
        Assert.False(string.IsNullOrEmpty(result.Message));
        using var db = database.CreateContext();
        Assert.Empty(db.HealthRecords);
    }

    // ---- Moves ----

    [Fact]
    public async Task Move_ChangesWhereTheAnimalIs_AndIsLogged()
    {
        var (creek, hill) = (AddPaddock("Creek"), AddPaddock("Hill"));
        var cow = AddAnimal("C1", creek);
        var entry = Move(cow, hill, Today, Morning);

        var result = Single(await sync.SyncAsync(Batch(moves: [entry]), Today));

        Assert.Equal(("move", OfflineSyncResult.Accepted, null), (result.Kind, result.Outcome, result.Message));
        using var db = database.CreateContext();
        Assert.Equal(hill, db.Animals.Single().CurrentPaddockId);
        var move = db.Movements.Single();
        Assert.Equal((creek, hill, Morning, entry.OfflineId), (move.FromPaddockId, move.ToPaddockId, move.RecordedAt, move.OfflineId));
    }

    [Fact]
    public async Task Move_SyncedLate_DoesNotUndoANewerMove_ButIsKeptInTheHistory()
    {
        var (creek, hill, flats) = (AddPaddock("Creek"), AddPaddock("Hill"), AddPaddock("Flats"));
        var cow = AddAnimal("C1", creek);
        // Online, later in the day: Creek -> Flats.
        AddMovement(cow, creek, flats, Today, Morning.AddHours(3));
        SetPaddock(cow, flats);

        // Offline, that morning: Creek -> Hill.
        var result = Single(await sync.SyncAsync(Batch(moves: [Move(cow, hill, Today, Morning)]), Today));

        Assert.Equal(OfflineSyncResult.Accepted, result.Outcome);
        Assert.Contains("history only", result.Message);
        using var db = database.CreateContext();
        Assert.Equal(flats, db.Animals.Single().CurrentPaddockId);
        Assert.Contains(db.Movements, m => m.ToPaddockId == hill && m.Date == Today);
    }

    [Fact]
    public async Task Move_OnALaterDate_ThanTheLastMove_ChangesWhereTheAnimalIs()
    {
        var (creek, hill) = (AddPaddock("Creek"), AddPaddock("Hill"));
        var cow = AddAnimal("C1", creek);
        // Recorded online later in real time, but for an earlier day.
        AddMovement(cow, null, creek, Today.AddDays(-3), Morning.AddHours(5));

        await sync.SyncAsync(Batch(moves: [Move(cow, hill, Today, Morning)]), Today);

        using var db = database.CreateContext();
        Assert.Equal(hill, db.Animals.Single().CurrentPaddockId);
    }

    [Fact]
    public async Task Moves_InOneBatch_AreAppliedInTheOrderTheyHappened()
    {
        var (creek, hill, flats) = (AddPaddock("Creek"), AddPaddock("Hill"), AddPaddock("Flats"));
        var cow = AddAnimal("C1", creek);

        // Sent out of order: the later move first.
        await sync.SyncAsync(Batch(moves: [Move(cow, flats, Today, Morning.AddHours(2)), Move(cow, hill, Today, Morning)]), Today);

        using var db = database.CreateContext();
        Assert.Equal(flats, db.Animals.Single().CurrentPaddockId);
        var moves = db.Movements.OrderBy(m => m.RecordedAt).ToList();
        Assert.Equal([(creek, hill), (hill, flats)], moves.Select(m => (m.FromPaddockId, m.ToPaddockId)));
    }

    [Fact]
    public async Task Move_IntoThePaddockItIsAlreadyIn_ChangesNothing()
    {
        var creek = AddPaddock("Creek");
        var cow = AddAnimal("C1", creek);

        var result = Single(await sync.SyncAsync(Batch(moves: [Move(cow, creek, Today, Morning)]), Today));

        Assert.Equal(OfflineSyncResult.Accepted, result.Outcome);
        Assert.Null(result.Id);
        using var db = database.CreateContext();
        Assert.Empty(db.Movements);
    }

    [Fact]
    public async Task Move_OfAnAnimalAddedOffline_InTheSameBatch_Works()
    {
        var (creek, hill) = (AddPaddock("Creek"), AddPaddock("Hill"));
        var calf = NewAnimal("K9", paddockId: creek);

        await sync.SyncAsync(Batch(
            animals: [calf],
            moves: [Move(null, hill, Today, Morning.AddHours(1)) with { AnimalOfflineId = calf.OfflineId }]), Today);

        using var db = database.CreateContext();
        Assert.Equal(hill, db.Animals.Single().CurrentPaddockId);
        Assert.Equal(2, db.Movements.Count());
    }

    [Fact]
    public async Task Move_SentTwice_IsOnlyAddedOnce()
    {
        var (creek, hill) = (AddPaddock("Creek"), AddPaddock("Hill"));
        var entry = Move(AddAnimal("C1", creek), hill, Today, Morning);
        await sync.SyncAsync(Batch(moves: [entry]), Today);

        var second = Single(await sync.SyncAsync(Batch(moves: [entry]), Today));

        Assert.Equal(OfflineSyncResult.Duplicate, second.Outcome);
        using var db = database.CreateContext();
        Assert.Single(db.Movements);
    }

    [Fact]
    public async Task Move_OfAnAnimalThatHasLeftTheFarm_IntoAPaddock_IsRejected()
    {
        var hill = AddPaddock("Hill");
        var sold = AddAnimal("S1", status: "Sold");

        var result = Single(await sync.SyncAsync(Batch(moves: [Move(sold, hill, Today, Morning)]), Today));

        Assert.Equal(OfflineSyncResult.Rejected, result.Outcome);
        Assert.Equal("S1 is marked Sold, so it can't go in a paddock.", result.Message);
    }

    [Fact]
    public async Task Move_ToAPaddockThatWasDeleted_IsRejected()
    {
        var cow = AddAnimal("C1");

        var result = Single(await sync.SyncAsync(Batch(moves: [Move(cow, 999, Today, Morning)]), Today));

        Assert.Equal(OfflineSyncResult.Rejected, result.Outcome);
    }

    // ---- Helpers ----

    private static OfflineSyncResult Single(OfflineSyncResponse response) => Assert.Single(response.Results);

    private static OfflineSyncBatch Batch(
        List<OfflineNewAnimal>? animals = null, List<OfflineTreatment>? treatments = null, List<OfflineMove>? moves = null) =>
        new(animals, treatments, moves);

    [Fact]
    public async Task ANewAnimal_KeepsItsOriginAndPurchaseDate()
    {
        var bought = NewAnimal("P1") with { Origin = "Purchased", PurchaseDate = Today };
        var bred = NewAnimal("B1") with { Origin = "OwnerBred", PurchaseDate = Today };

        await new OfflineSync(database.Factory).SyncAsync(new([bought, bred], null, null), Today);

        await using var db = database.CreateContext();
        Assert.Equal(
            [("B1", AnimalOrigin.OwnerBred, null), ("P1", AnimalOrigin.Purchased, Today)],
            db.Animals.OrderBy(a => a.TagNumber).AsEnumerable().Select(a => (a.TagNumber, a.Origin!.Value, a.PurchaseDate)));
    }

    [Theory]
    [InlineData(null, 0, "has no origin")]
    [InlineData("Borrowed", 0, "isn't an origin")]
    [InlineData("Purchased", 1, "after the day it was recorded")]
    [InlineData("Purchased", -2, "before the birth date")]
    public async Task ANewAnimal_WithABadOriginOrPurchaseDate_IsRejected(string? origin, int daysFromToday, string reason)
    {
        var entry = NewAnimal("P1") with { Origin = origin, PurchaseDate = Today.AddDays(daysFromToday), BirthDate = Today.AddDays(-1) };

        var response = await new OfflineSync(database.Factory).SyncAsync(new([entry], null, null), Today);

        var result = Assert.Single(response.Results);
        Assert.Equal(OfflineSyncResult.Rejected, result.Outcome);
        Assert.Contains(reason, result.Message);
        await using var db = database.CreateContext();
        Assert.Empty(db.Animals);
    }

    private OfflineNewAnimal NewAnimal(string tag, int? paddockId = null) => new(
        Guid.NewGuid(), tag, null, "Cow", null, false, null, null, database.StatusId("Active"), paddockId, null, null, null, Today, Morning, "OwnerBred", null);

    private static OfflineTreatment Treatment(int? animalId) =>
        new(Guid.NewGuid(), animalId, null, Today, "Drench", "Ivomec", "10 mL", "Sam", 0, null);

    private static OfflineMove Move(int? animalId, int? toPaddockId, DateOnly date, DateTime recordedAt) =>
        new(Guid.NewGuid(), animalId, null, toPaddockId, date, recordedAt, null);

    private int AddPaddock(string name)
    {
        using var db = database.CreateContext();
        var paddock = new Paddock { Name = name };
        db.Paddocks.Add(paddock);
        db.SaveChanges();
        return paddock.Id;
    }

    private int AddAnimal(string tag, int? paddockId = null, string status = "Active")
    {
        var statusId = database.StatusId(status);
        using var db = database.CreateContext();
        var animal = new Animal { TagNumber = tag, Class = AnimalClass.Cow, StatusId = statusId, CurrentPaddockId = paddockId };
        db.Animals.Add(animal);
        db.SaveChanges();
        return animal.Id;
    }

    private void AddMovement(int animalId, int? from, int? to, DateOnly date, DateTime recordedAt)
    {
        using var db = database.CreateContext();
        db.Movements.Add(new Movement { AnimalId = animalId, FromPaddockId = from, ToPaddockId = to, Date = date, RecordedAt = recordedAt });
        db.SaveChanges();
    }

    private void SetPaddock(int animalId, int paddockId)
    {
        using var db = database.CreateContext();
        db.Animals.Where(a => a.Id == animalId).ExecuteUpdate(s => s.SetProperty(a => a.CurrentPaddockId, paddockId));
    }
}
