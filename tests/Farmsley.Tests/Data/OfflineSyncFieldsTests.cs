using Farmsley.Web.Domain;
using Farmsley.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Farmsley.Tests.Data;

/// <summary>The fields offline sync relies on: an offline id that can't repeat, and when each move was recorded.</summary>
public class OfflineSyncFieldsTests
{
    [Fact]
    public void ExistingMoves_GetMidnightOnTheirOwnDate_AsTheirRecordedTime()
    {
        using var database = new TestDatabase(migrate: false);
        using (var db = database.CreateContext())
        {
            db.GetService<IMigrator>().Migrate("20261129011606_AddPaddockBoundary");
        }
        Execute(database.Connection, """
            INSERT INTO Animals (TagNumber, Class, StatusId, IsPregnant, CreatedAt)
              VALUES ('A1', 'Cow', (SELECT Id FROM Statuses WHERE Name = 'Active'), 0, '2026-11-01 00:00:00');
            INSERT INTO Movements (AnimalId, Date) VALUES ((SELECT Id FROM Animals WHERE TagNumber = 'A1'), '2026-11-20');
            """);

        using (var db = database.CreateContext())
        {
            db.Database.Migrate();

            var move = db.Movements.Single();
            Assert.Equal(new DateTime(2026, 11, 20, 0, 0, 0), move.RecordedAt);
            Assert.Null(move.OfflineId);
        }
    }

    [Fact]
    public async Task AHealthRecordSentTwice_IsRefusedTheSecondTime()
    {
        using var database = new TestDatabase();
        var animalId = AddAnimal(database, "A1");
        var offlineId = Guid.NewGuid();

        await using (var db = database.CreateContext())
        {
            db.HealthRecords.Add(Treatment(animalId, offlineId));
            await db.SaveChangesAsync();
        }

        await using (var db = database.CreateContext())
        {
            db.HealthRecords.Add(Treatment(animalId, offlineId));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task AMoveSentTwice_IsRefusedTheSecondTime()
    {
        using var database = new TestDatabase();
        var animalId = AddAnimal(database, "A1");
        var offlineId = Guid.NewGuid();

        await using (var db = database.CreateContext())
        {
            db.Movements.Add(new Movement { AnimalId = animalId, Date = new DateOnly(2026, 12, 1), OfflineId = offlineId });
            await db.SaveChangesAsync();
        }

        await using (var db = database.CreateContext())
        {
            db.Movements.Add(new Movement { AnimalId = animalId, Date = new DateOnly(2026, 12, 1), OfflineId = offlineId });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task ANewAnimalSentTwice_IsRefusedTheSecondTime()
    {
        using var database = new TestDatabase();
        var offlineId = Guid.NewGuid();
        AddAnimal(database, "A1", offlineId);

        await using var db = database.CreateContext();
        db.Animals.Add(new Animal { TagNumber = "A2", StatusId = database.StatusId("Active"), OfflineId = offlineId });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task RecordsEnteredOnline_HaveNoOfflineId_AndThereCanBeAnyNumberOfThem()
    {
        using var database = new TestDatabase();
        var first = AddAnimal(database, "A1");
        AddAnimal(database, "A2");

        await using var db = database.CreateContext();
        db.HealthRecords.AddRange(Treatment(first, null), Treatment(first, null));
        await db.SaveChangesAsync();

        Assert.Equal(2, await db.Animals.CountAsync(a => a.OfflineId == null));
        Assert.Equal(2, await db.HealthRecords.CountAsync(h => h.OfflineId == null));
    }

    [Fact]
    public async Task MovesMadeOnline_RecordWhenTheyWereMade()
    {
        using var database = new TestDatabase();
        var animalId = AddAnimal(database, "A1");
        var paddock = new Paddock { Name = "River" };
        await using (var setup = database.CreateContext())
        {
            setup.Paddocks.Add(paddock);
            await setup.SaveChangesAsync();
        }
        var before = DateTime.UtcNow;

        await new HerdService(database.Factory).MoveAsync([animalId], paddock.Id, new DateOnly(2026, 12, 1), null);

        await using var db = database.CreateContext();
        var move = await db.Movements.SingleAsync();
        Assert.InRange(move.RecordedAt, before.AddSeconds(-1), DateTime.UtcNow.AddSeconds(1));
        Assert.Null(move.OfflineId);
    }

    private static HealthRecord Treatment(int animalId, Guid? offlineId) => new()
    {
        AnimalId = animalId,
        Date = new DateOnly(2026, 12, 1),
        Type = HealthRecordType.Drench,
        Product = "Drench A",
        OfflineId = offlineId,
    };

    private static int AddAnimal(TestDatabase database, string tag, Guid? offlineId = null)
    {
        using var db = database.CreateContext();
        var animal = new Animal { TagNumber = tag, StatusId = database.StatusId("Active"), OfflineId = offlineId };
        db.Animals.Add(animal);
        db.SaveChanges();
        return animal.Id;
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
