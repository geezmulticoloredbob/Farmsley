using FarmManagement.Web.Data;
using FarmManagement.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FarmManagement.Web.Services;

/// <summary>Herd operations that touch more than one table or need logic beyond a simple query.</summary>
public class HerdService(IDbContextFactory<ApplicationDbContext> dbFactory)
{
    /// <summary>Moves animals into a paddock (or off-farm when <paramref name="toPaddockId"/> is null) and logs a movement for each.</summary>
    public async Task MoveAsync(IEnumerable<int> animalIds, int? toPaddockId, DateOnly date, string? notes)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var ids = animalIds.ToList();
        var animals = await db.Animals.Where(a => ids.Contains(a.Id)).ToListAsync();

        foreach (var animal in animals.Where(a => a.CurrentPaddockId != toPaddockId))
        {
            db.Movements.Add(new Movement
            {
                AnimalId = animal.Id,
                FromPaddockId = animal.CurrentPaddockId,
                ToPaddockId = toPaddockId,
                Date = date,
                Notes = notes
            });
            animal.CurrentPaddockId = toPaddockId;
        }

        await db.SaveChangesAsync();
    }

    /// <summary>Active animals with a health record whose meat withholding period has not yet ended, soonest-clear first.</summary>
    public async Task<List<(Animal Animal, DateOnly Until)>> GetAnimalsInWithholdingAsync(DateOnly today)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var records = await db.HealthRecords
            .Include(h => h.Animal)
            .Where(h => h.WithholdingDays > 0 && h.Animal.Status == AnimalStatus.Active)
            .ToListAsync();

        return records
            .Where(h => h.IsInWithholding(today))
            .GroupBy(h => h.Animal)
            .Select(g => (g.Key, g.Max(h => h.WithholdingUntil)))
            .OrderBy(x => x.Item2)
            .ToList();
    }
}
