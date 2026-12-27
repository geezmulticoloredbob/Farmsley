using Farmsley.Web.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Farmsley.Tests.Data;

public class AnimalOriginTests
{
    [Fact]
    public void ExistingAnimals_WithAPurchaseDate_BecomePurchased_AndTheRestStayUnrecorded()
    {
        using var database = new TestDatabase(migrate: false);
        using (var db = database.CreateContext())
        {
            db.GetService<IMigrator>().Migrate("20261222075227_AddOfflineSyncFields");
        }
        using (var command = database.Connection.CreateCommand())
        {
            command.CommandText = """
                INSERT INTO Animals (TagNumber, Class, StatusId, IsPregnant, CreatedAt, PurchaseDate)
                  VALUES ('A1', 'Cow', (SELECT Id FROM Statuses WHERE Name = 'Active'), 0, '2026-11-01 00:00:00', '2025-03-14'),
                         ('A2', 'Cow', (SELECT Id FROM Statuses WHERE Name = 'Active'), 0, '2026-11-01 00:00:00', NULL);
                """;
            command.ExecuteNonQuery();
        }

        using (var db = database.CreateContext())
        {
            db.Database.Migrate();

            Assert.Equal([AnimalOrigin.Purchased, null], db.Animals.OrderBy(a => a.TagNumber).Select(a => a.Origin));
        }
    }
}
