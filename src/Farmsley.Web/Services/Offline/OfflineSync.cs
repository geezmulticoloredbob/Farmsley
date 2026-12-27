using Farmsley.Web.Data;
using Farmsley.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace Farmsley.Web.Services.Offline;

/// <summary>
/// Saves what was recorded on a phone with no signal: new animals, treatments and moves.
/// <list type="bullet">
/// <item>It only ever adds records; it never edits or deletes what's already there.</item>
/// <item>Each entry carries the phone's OfflineId, so a batch sent twice (a retry on bad signal) adds nothing the second time.</item>
/// <item>Treatments and moves can point at a new animal by its OfflineId, before it has a server id.</item>
/// <item>A move only changes where the animal is now if it's the animal's latest move, so a move synced late doesn't undo a newer one.</item>
/// <item>Anything that can't be saved, such as a new animal with a tag that's taken, is rejected with a reason for the phone to show.
/// It's never merged or guessed.</item>
/// </list>
/// Each entry is saved on its own, so one rejected entry doesn't hold up the rest.
/// </summary>
public class OfflineSync(IDbContextFactory<ApplicationDbContext> dbFactory)
{
    public const int MaxEntries = 500;

    public async Task<OfflineSyncResponse> SyncAsync(OfflineSyncBatch batch, DateOnly today)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var results = new List<OfflineSyncResult>();

        // New animals first, so treatments and moves in the same batch can find them. Moves in the order they happened.
        foreach (var entry in batch.Animals ?? [])
        {
            results.Add(await SaveAsync(db, "animal", entry.OfflineId, () => AddAnimalAsync(db, entry, today)));
        }
        foreach (var entry in batch.Treatments ?? [])
        {
            results.Add(await SaveAsync(db, "treatment", entry.OfflineId, () => AddTreatmentAsync(db, entry, today)));
        }
        foreach (var entry in (batch.Moves ?? []).OrderBy(m => m.Date).ThenBy(m => Utc(m.RecordedAt)))
        {
            results.Add(await SaveAsync(db, "move", entry.OfflineId, () => AddMoveAsync(db, entry, today)));
        }

        return new OfflineSyncResponse(results);
    }

    private static async Task<OfflineSyncResult> SaveAsync(
        ApplicationDbContext db, string kind, Guid offlineId, Func<Task<Outcome>> add)
    {
        if (offlineId == Guid.Empty)
        {
            return new(kind, offlineId, OfflineSyncResult.Rejected, null, "It has no offline id.");
        }

        var existing = kind switch
        {
            "animal" => await db.Animals.Where(a => a.OfflineId == offlineId).Select(a => (int?)a.Id).FirstOrDefaultAsync(),
            "treatment" => await db.HealthRecords.Where(h => h.OfflineId == offlineId).Select(h => (int?)h.Id).FirstOrDefaultAsync(),
            _ => await db.Movements.Where(m => m.OfflineId == offlineId).Select(m => (int?)m.Id).FirstOrDefaultAsync(),
        };
        if (existing is not null)
        {
            return new(kind, offlineId, OfflineSyncResult.Duplicate, existing, null);
        }

        try
        {
            var outcome = await add();
            if (!outcome.Ok)
            {
                db.ChangeTracker.Clear();
                return new(kind, offlineId, OfflineSyncResult.Rejected, null, outcome.Message);
            }
            return new(kind, offlineId, OfflineSyncResult.Accepted, outcome.Id, outcome.Message);
        }
        catch (DbUpdateException)
        {
            // e.g. the same tag added online a moment ago. Drop the half-added entry so it doesn't block the next one.
            db.ChangeTracker.Clear();
            return new(kind, offlineId, OfflineSyncResult.Rejected, null, "It couldn't be saved. Check it and try again.");
        }
    }

    private static async Task<Outcome> AddAnimalAsync(ApplicationDbContext db, OfflineNewAnimal entry, DateOnly today)
    {
        var tag = entry.Tag?.Trim() ?? "";
        if (tag.Length == 0) return Outcome.Reject("It has no tag number.");
        if (tag.Length > 50) return Outcome.Reject("The tag number is longer than 50 characters.");
        if (entry.Name?.Trim().Length > 100) return Outcome.Reject("The name is longer than 100 characters.");
        if (!Enum.TryParse<AnimalClass>(entry.Class, ignoreCase: true, out var animalClass) || !Enum.IsDefined(animalClass))
        {
            return Outcome.Reject($"\"{entry.Class}\" isn't a class.");
        }
        CalfType? calfType = null;
        if (animalClass == AnimalClass.Calf && !string.IsNullOrEmpty(entry.CalfType))
        {
            if (!Enum.TryParse<CalfType>(entry.CalfType, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
            {
                return Outcome.Reject($"\"{entry.CalfType}\" isn't a calf type.");
            }
            calfType = parsed;
        }
        if (string.IsNullOrEmpty(entry.Origin)) return Outcome.Reject("It has no origin. Edit it and choose Purchased or Owner Bred.");
        if (!Enum.TryParse<AnimalOrigin>(entry.Origin, ignoreCase: true, out var origin) || !Enum.IsDefined(origin))
        {
            return Outcome.Reject($"\"{entry.Origin}\" isn't an origin.");
        }
        var purchaseDate = origin == AnimalOrigin.Purchased ? entry.PurchaseDate : null;
        if (purchaseDate > entry.Date) return Outcome.Reject("The purchase date is after the day it was recorded.");
        if (purchaseDate < entry.BirthDate) return Outcome.Reject("The purchase date is before the birth date.");
        if (entry.BirthDate > entry.Date) return Outcome.Reject("The birth date is after the day it was recorded.");
        if (entry.Date > today) return Outcome.Reject("It's dated in the future.");
        if (entry.RecordedAt == default) return Outcome.Reject("It has no time recorded.");
        var recordedAt = Utc(entry.RecordedAt);

        if (await db.Animals.AnyAsync(a => a.TagNumber == tag))
        {
            return Outcome.Reject($"Tag {tag} is already in use.");
        }
        var status = await db.Statuses.FindAsync(entry.StatusId);
        if (status is null) return Outcome.Reject("Its status no longer exists.");
        if (entry.BreedId is not null && await db.Breeds.FindAsync(entry.BreedId) is null)
        {
            return Outcome.Reject("Its breed no longer exists.");
        }
        if (entry.DamId is not null && await db.Animals.FindAsync(entry.DamId) is null)
        {
            return Outcome.Reject("Its dam is no longer in the herd records.");
        }
        if (entry.SireId is not null && await db.Animals.FindAsync(entry.SireId) is null)
        {
            return Outcome.Reject("Its sire is no longer in the herd records.");
        }
        var paddockId = status.OnFarm ? entry.PaddockId : null;
        if (paddockId is not null && await db.Paddocks.FindAsync(paddockId) is null)
        {
            return Outcome.Reject("Its paddock no longer exists.");
        }

        var animal = new Animal
        {
            OfflineId = entry.OfflineId,
            TagNumber = tag,
            Name = string.IsNullOrWhiteSpace(entry.Name) ? null : entry.Name.Trim(),
            Class = animalClass,
            CalfType = calfType,
            IsPregnant = entry.IsPregnant && animalClass is AnimalClass.Cow or AnimalClass.Heifer,
            BreedId = entry.BreedId,
            BirthDate = entry.BirthDate,
            Origin = origin,
            PurchaseDate = purchaseDate,
            StatusId = status.Id,
            DamId = entry.DamId,
            SireId = entry.SireId,
            Notes = string.IsNullOrWhiteSpace(entry.Notes) ? null : entry.Notes,
            CurrentPaddockId = paddockId,
            CreatedAt = recordedAt,
        };
        db.Animals.Add(animal);
        if (paddockId is not null)
        {
            // Logged like a new animal added online with a starting paddock.
            db.Movements.Add(new Movement
            {
                Animal = animal, ToPaddockId = paddockId, Date = entry.Date, RecordedAt = recordedAt, Notes = "Added to herd",
            });
        }
        await db.SaveChangesAsync();
        return Outcome.Saved(animal.Id);
    }

    private static async Task<Outcome> AddTreatmentAsync(ApplicationDbContext db, OfflineTreatment entry, DateOnly today)
    {
        var product = entry.Product?.Trim() ?? "";
        if (product.Length == 0) return Outcome.Reject("It has no product.");
        if (product.Length > 150) return Outcome.Reject("The product is longer than 150 characters.");
        if (entry.Dose?.Length > 100) return Outcome.Reject("The dose is longer than 100 characters.");
        if (entry.AdministeredBy?.Length > 100) return Outcome.Reject("\"Given by\" is longer than 100 characters.");
        if (entry.WithholdingDays is < 0 or > 3650) return Outcome.Reject("Withholding must be between 0 and 3650 days.");
        if (!Enum.TryParse<HealthRecordType>(entry.Type, ignoreCase: true, out var type) || !Enum.IsDefined(type))
        {
            return Outcome.Reject($"\"{entry.Type}\" isn't a treatment type.");
        }
        if (entry.Date > today) return Outcome.Reject("It's dated in the future.");

        var (animal, missing) = await FindAnimalAsync(db, entry.AnimalId, entry.AnimalOfflineId);
        if (animal is null) return Outcome.Reject(missing!);

        var record = new HealthRecord
        {
            OfflineId = entry.OfflineId,
            AnimalId = animal.Id,
            Date = entry.Date,
            Type = type,
            Product = product,
            Dose = string.IsNullOrWhiteSpace(entry.Dose) ? null : entry.Dose,
            AdministeredBy = string.IsNullOrWhiteSpace(entry.AdministeredBy) ? null : entry.AdministeredBy,
            WithholdingDays = entry.WithholdingDays,
            Notes = string.IsNullOrWhiteSpace(entry.Notes) ? null : entry.Notes,
        };
        db.HealthRecords.Add(record);
        await db.SaveChangesAsync();
        return Outcome.Saved(record.Id);
    }

    private static async Task<Outcome> AddMoveAsync(ApplicationDbContext db, OfflineMove entry, DateOnly today)
    {
        if (entry.Date > today) return Outcome.Reject("It's dated in the future.");
        if (entry.RecordedAt == default) return Outcome.Reject("It has no time recorded.");
        var recordedAt = Utc(entry.RecordedAt);
        var (animal, missing) = await FindAnimalAsync(db, entry.AnimalId, entry.AnimalOfflineId);
        if (animal is null) return Outcome.Reject(missing!);
        if (entry.ToPaddockId is not null && await db.Paddocks.FindAsync(entry.ToPaddockId) is null)
        {
            return Outcome.Reject("That paddock no longer exists.");
        }
        var status = await db.Statuses.FindAsync(animal.StatusId);
        if (entry.ToPaddockId is not null && status?.OnFarm == false)
        {
            return Outcome.Reject($"{animal.TagNumber} is marked {status.Name}, so it can't go in a paddock.");
        }

        // Latest by (Date, RecordedAt): a move recorded online since this one, or later in the day, keeps its say.
        var newer = await db.Movements
            .Where(m => m.AnimalId == animal.Id)
            .Where(m => m.Date > entry.Date || (m.Date == entry.Date && m.RecordedAt > recordedAt))
            .AnyAsync();

        int? fromPaddockId;
        if (newer)
        {
            // Goes into the history only. It came from wherever the move before it took the animal.
            fromPaddockId = await db.Movements
                .Where(m => m.AnimalId == animal.Id)
                .Where(m => m.Date < entry.Date || (m.Date == entry.Date && m.RecordedAt < recordedAt))
                .OrderByDescending(m => m.Date).ThenByDescending(m => m.RecordedAt)
                .Select(m => m.ToPaddockId)
                .FirstOrDefaultAsync();
        }
        else
        {
            if (animal.CurrentPaddockId == entry.ToPaddockId)
            {
                // Someone already moved it there (online, or in an earlier entry). Nothing to record, like a move online.
                return Outcome.NothingChanged("It was already there, so nothing changed.");
            }
            fromPaddockId = animal.CurrentPaddockId;
            animal.CurrentPaddockId = entry.ToPaddockId;
        }

        var move = new Movement
        {
            OfflineId = entry.OfflineId,
            AnimalId = animal.Id,
            FromPaddockId = fromPaddockId,
            ToPaddockId = entry.ToPaddockId,
            Date = entry.Date,
            RecordedAt = recordedAt,
            Notes = string.IsNullOrWhiteSpace(entry.Notes) ? null : entry.Notes,
        };
        db.Movements.Add(move);
        await db.SaveChangesAsync();
        return Outcome.Saved(move.Id, newer ? "Saved in the history only: a newer move says where it is now." : null);
    }

    /// <summary>The animal an entry is about: by server id, or by the OfflineId of an animal added offline.</summary>
    private static async Task<(Animal? Animal, string? Missing)> FindAnimalAsync(ApplicationDbContext db, int? id, Guid? offlineId)
    {
        if (id is not null)
        {
            return await db.Animals.FindAsync(id) is { } byId ? (byId, null) : (null, "That animal is no longer in the herd records.");
        }
        if (offlineId is not null)
        {
            return await db.Animals.FirstOrDefaultAsync(a => a.OfflineId == offlineId) is { } byOfflineId
                ? (byOfflineId, null)
                : (null, "It's for a new animal that hasn't been added. Sort that animal out first.");
        }
        return (null, "It doesn't say which animal.");
    }

    /// <summary>The phone may send local times or times with an offset; store them all as UTC like the rest of the app.</summary>
    private static DateTime Utc(DateTime time) => time.Kind switch
    {
        DateTimeKind.Local => time.ToUniversalTime(),
        DateTimeKind.Unspecified => DateTime.SpecifyKind(time, DateTimeKind.Utc),
        _ => time,
    };

    private sealed record Outcome(bool Ok, int? Id, string? Message)
    {
        public static Outcome Saved(int id, string? note = null) => new(true, id, note);
        public static Outcome NothingChanged(string note) => new(true, null, note);
        public static Outcome Reject(string reason) => new(false, null, reason);
    }
}

/// <summary>What the phone sends: everything it recorded offline that hasn't synced yet.</summary>
public record OfflineSyncBatch(List<OfflineNewAnimal>? Animals, List<OfflineTreatment>? Treatments, List<OfflineMove>? Moves)
{
    public int Count => (Animals?.Count ?? 0) + (Treatments?.Count ?? 0) + (Moves?.Count ?? 0);
}

/// <param name="Date">The farm date it was recorded; also the date of its "Added to herd" move if it has a paddock.</param>
/// <param name="RecordedAt">When it was recorded on the phone (UTC).</param>
public record OfflineNewAnimal(
    Guid OfflineId,
    string? Tag,
    string? Name,
    string? Class,
    string? CalfType,
    bool IsPregnant,
    int? BreedId,
    DateOnly? BirthDate,
    int StatusId,
    int? PaddockId,
    int? DamId,
    int? SireId,
    string? Notes,
    DateOnly Date,
    DateTime RecordedAt,
    string? Origin,
    DateOnly? PurchaseDate);

/// <summary>A health record. Give <paramref name="AnimalId"/>, or <paramref name="AnimalOfflineId"/> for an animal added offline.</summary>
public record OfflineTreatment(
    Guid OfflineId,
    int? AnimalId,
    Guid? AnimalOfflineId,
    DateOnly Date,
    string? Type,
    string? Product,
    string? Dose,
    string? AdministeredBy,
    int WithholdingDays,
    string? Notes);

/// <param name="ToPaddockId">Null moves the animal off-farm.</param>
/// <param name="RecordedAt">When it was recorded on the phone (UTC); with Date, decides which move is the latest.</param>
public record OfflineMove(
    Guid OfflineId,
    int? AnimalId,
    Guid? AnimalOfflineId,
    int? ToPaddockId,
    DateOnly Date,
    DateTime RecordedAt,
    string? Notes);

public record OfflineSyncResponse(List<OfflineSyncResult> Results);

/// <param name="Kind">animal, treatment or move.</param>
/// <param name="Outcome">accepted, duplicate (already saved by an earlier sync; nothing added) or rejected.</param>
/// <param name="Id">The server id of the saved record, if there is one.</param>
/// <param name="Message">Why it was rejected, or a note on an accepted entry.</param>
public record OfflineSyncResult(string Kind, Guid OfflineId, string Outcome, int? Id, string? Message)
{
    public const string Accepted = "accepted";
    public const string Duplicate = "duplicate";
    public const string Rejected = "rejected";
}
