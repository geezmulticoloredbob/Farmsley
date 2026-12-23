using Farmsley.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Farmsley.Web.Services.Offline;

/// <summary>
/// The copy of the herd a phone keeps so it can look animals up, and record treatments, moves and new animals, with no signal.
/// It's everything the offline pages need and nothing else: no health history, movement history or paddock maps.
/// Every animal is included, sold and dead ones too (their status says so), so the phone can warn about a tag that's taken.
/// </summary>
public class OfflineHerd(IDbContextFactory<ApplicationDbContext> dbFactory)
{
    public async Task<OfflineHerdCopy> GetAsync(DateOnly today, DateTime now)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        // Withholding end dates are worked out in memory: SQLite can't add days to a date column in a query.
        var withholding = (await db.HealthRecords
                .Where(h => h.WithholdingDays > 0)
                .Select(h => new { h.AnimalId, h.Date, h.WithholdingDays })
                .ToListAsync())
            .Select(h => (h.AnimalId, Until: h.Date.AddDays(h.WithholdingDays)))
            .Where(h => today < h.Until)
            .GroupBy(h => h.AnimalId)
            .ToDictionary(g => g.Key, g => g.Max(h => h.Until));

        var animals = (await db.Animals
                .AsNoTracking()
                .OrderBy(a => a.TagNumber)
                .ToListAsync())
            .Select(a => new OfflineAnimal(
                a.Id, a.TagNumber, a.Name, a.Class.ToString(), a.CalfType?.ToString(), a.IsPregnant, a.BreedId,
                a.BirthDate, a.StatusId, a.CurrentPaddockId, a.DamId, a.SireId, a.Notes,
                withholding.TryGetValue(a.Id, out var until) ? until : null))
            .ToList();

        return new OfflineHerdCopy(
            now,
            today,
            animals,
            await db.Paddocks.OrderBy(p => p.Name).Select(p => new OfflineItem(p.Id, p.Name)).ToListAsync(),
            await db.Breeds.OrderBy(b => b.Name).Select(b => new OfflineItem(b.Id, b.Name)).ToListAsync(),
            await db.Statuses.OrderBy(s => s.Name).Select(s => new OfflineStatus(s.Id, s.Name, s.OnFarm)).ToListAsync());
    }
}

/// <param name="CopiedAt">When the copy was made (UTC), so the phone can say how old its copy is.</param>
/// <param name="Today">The farm's date when the copy was made; withholding dates are worked out for this day.</param>
public record OfflineHerdCopy(
    DateTime CopiedAt,
    DateOnly Today,
    List<OfflineAnimal> Animals,
    List<OfflineItem> Paddocks,
    List<OfflineItem> Breeds,
    List<OfflineStatus> Statuses);

/// <param name="Class">Cow, Heifer, Bull, Steer or Calf.</param>
/// <param name="CalfType">Heifer, Bull or Steer for calves where it's recorded, otherwise null.</param>
/// <param name="WithholdingUntil">The day the animal is clear to sell for meat, if it isn't yet; otherwise null.</param>
public record OfflineAnimal(
    int Id,
    string Tag,
    string? Name,
    string Class,
    string? CalfType,
    bool IsPregnant,
    int? BreedId,
    DateOnly? BirthDate,
    int StatusId,
    int? PaddockId,
    int? DamId,
    int? SireId,
    string? Notes,
    DateOnly? WithholdingUntil);

public record OfflineItem(int Id, string Name);

public record OfflineStatus(int Id, string Name, bool OnFarm);

public static class OfflineEndpoints
{
    /// <summary>
    /// /api/offline/herd: the herd copy for the phone. Signed-in users only; a signed-out request gets 401 rather than
    /// the login page, so the phone can tell "please sign in again" apart from "no signal".
    /// </summary>
    public static void MapOfflineApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/offline").RequireAuthorization();

        api.MapGet("/herd", async (OfflineHerd herd, TimeProvider clock, HttpContext http) =>
        {
            // Farm data: never keep it in a shared or browser HTTP cache. The phone stores it itself.
            http.Response.Headers.CacheControl = "no-store";
            var now = clock.GetUtcNow();
            return await herd.GetAsync(DateOnly.FromDateTime(clock.GetLocalNow().DateTime), now.UtcDateTime);
        });
    }
}
