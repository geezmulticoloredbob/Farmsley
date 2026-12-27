using System.ComponentModel.DataAnnotations;

namespace Farmsley.Web.Domain;

public class Animal
{
    public int Id { get; set; }

    [Required, MaxLength(50)]
    public string TagNumber { get; set; } = "";

    [MaxLength(100)]
    public string? Name { get; set; }

    public AnimalClass Class { get; set; }

    /// <summary>Only used when <see cref="Class"/> is Calf; null means not yet recorded.</summary>
    public CalfType? CalfType { get; set; }

    /// <summary>Only used for cows and heifers (see <see cref="CanBePregnant"/>).</summary>
    public bool IsPregnant { get; set; }

    public int? BreedId { get; set; }
    public Breed? Breed { get; set; }

    public DateOnly? BirthDate { get; set; }

    public AnimalOrigin? Origin { get; set; }

    /// <summary>When the animal was bought in; null for animals bred on the farm or not recorded.</summary>
    public DateOnly? PurchaseDate { get; set; }

    public int StatusId { get; set; }
    public AnimalStatus Status { get; set; } = null!;

    public int? DamId { get; set; }
    public Animal? Dam { get; set; }

    public int? SireId { get; set; }
    public Animal? Sire { get; set; }

    public int? CurrentPaddockId { get; set; }
    public Paddock? CurrentPaddock { get; set; }

    public string? Notes { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Set by the phone when this was recorded offline, so a sync that's sent twice (e.g. retried on bad signal) can't
    /// add it twice, and so other offline entries can refer to it before it has a server id. Null if entered online.
    /// </summary>
    public Guid? OfflineId { get; set; }

    public List<HealthRecord> HealthRecords { get; set; } = [];
    public List<Movement> Movements { get; set; } = [];

    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? TagNumber : $"{TagNumber} ({Name})";

    public bool CanBePregnant => Class is AnimalClass.Cow or AnimalClass.Heifer;

    /// <summary>"Calf – Heifer" for calves with a known type, otherwise just the class.</summary>
    public string ClassDisplay => Class == AnimalClass.Calf && CalfType is not null ? $"Calf – {CalfType}" : Class.ToString();
}

public enum AnimalClass
{
    Cow,
    Heifer,
    Bull,
    Steer,
    Calf
}

public enum AnimalOrigin
{
    Purchased,
    OwnerBred
}

public static class AnimalOriginExtensions
{
    public static string DisplayName(this AnimalOrigin origin) => origin == AnimalOrigin.OwnerBred ? "Owner Bred" : origin.ToString();
}

public enum CalfType
{
    Heifer,
    Bull,
    Steer
}
