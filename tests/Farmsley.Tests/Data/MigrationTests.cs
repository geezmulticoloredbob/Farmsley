using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Farmsley.Tests.Data;

public class MigrationTests
{
    [Fact]
    public void Migrations_ApplyToEmptyDatabase_AndMatchTheModel()
    {
        using var database = new TestDatabase();
        using var db = database.CreateContext();

        Assert.Empty(db.Database.GetPendingMigrations());
        // Fails if someone changed an entity without adding a migration.
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public void AddBreedsList_CarriesOverFreeTextBreeds()
    {
        using var database = new TestDatabase(migrate: false);
        using (var db = database.CreateContext())
        {
            db.GetService<IMigrator>().Migrate("20261115111237_SplitClassAndCalfType");
        }

        Execute(database.Connection, """
            INSERT INTO Animals (TagNumber, Class, Breed, Status, CreatedAt) VALUES
              ('A1', 'Cow', 'Angus', 'Active', '2026-11-16'),
              ('A2', 'Cow', ' angus ', 'Active', '2026-11-16'),
              ('H1', 'Cow', 'Hereford', 'Active', '2026-11-16'),
              ('N1', 'Cow', NULL, 'Active', '2026-11-16'),
              ('N2', 'Cow', '  ', 'Active', '2026-11-16');
            """);

        using (var db = database.CreateContext())
        {
            db.Database.Migrate();

            var breeds = db.Breeds.OrderBy(b => b.Name).Select(b => b.Name).ToList();
            Assert.Equal(2, breeds.Count);
            Assert.Equal("angus", breeds[0], ignoreCase: true);
            Assert.Equal("Hereford", breeds[1]);

            var byTag = db.Animals.Include(a => a.Breed).ToDictionary(a => a.TagNumber);
            Assert.Equal(byTag["A1"].BreedId, byTag["A2"].BreedId);
            Assert.Equal("Hereford", byTag["H1"].Breed?.Name);
            Assert.Null(byTag["N1"].BreedId);
            Assert.Null(byTag["N2"].BreedId);
        }
    }

    [Fact]
    public void AddStatusesList_StartsWithTheOldStatusesAndCarriesAnimalsOver()
    {
        using var database = new TestDatabase(migrate: false);
        using (var db = database.CreateContext())
        {
            db.GetService<IMigrator>().Migrate("20261116081535_AddBreedsList");
        }

        Execute(database.Connection, """
            INSERT INTO Animals (TagNumber, Class, Status, CreatedAt) VALUES
              ('A1', 'Cow', 'Active', '2026-11-24'),
              ('S1', 'Steer', 'Sold', '2026-11-24'),
              ('D1', 'Cow', 'Dead', '2026-11-24'),
              ('C1', 'Cow', 'Culled', '2026-11-24');
            """);

        using (var db = database.CreateContext())
        {
            db.Database.Migrate();

            var statuses = db.Statuses.OrderBy(s => s.Id).Select(s => new { s.Name, s.OnFarm }).ToList();
            Assert.Equal(["Active", "Sold", "Dead", "Culled"], statuses.Select(s => s.Name));
            Assert.Equal([true, false, false, false], statuses.Select(s => s.OnFarm));

            var byTag = db.Animals.Include(a => a.Status).ToDictionary(a => a.TagNumber, a => a.Status.Name);
            Assert.Equal("Active", byTag["A1"]);
            Assert.Equal("Sold", byTag["S1"]);
            Assert.Equal("Dead", byTag["D1"]);
            Assert.Equal("Culled", byTag["C1"]);
        }
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
