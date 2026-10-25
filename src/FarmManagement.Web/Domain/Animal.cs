using System.ComponentModel.DataAnnotations;

namespace FarmManagement.Web.Domain;

public class Animal
{
    public int Id { get; set; }

    [Required, MaxLength(50)]
    public string TagNumber { get; set; } = "";

    [MaxLength(100)]
    public string? Name { get; set; }

    public AnimalSex Sex { get; set; }

    [MaxLength(100)]
    public string? Breed { get; set; }

    public DateOnly? BirthDate { get; set; }

    public AnimalStatus Status { get; set; } = AnimalStatus.Active;

    public int? DamId { get; set; }
    public Animal? Dam { get; set; }

    public int? SireId { get; set; }
    public Animal? Sire { get; set; }

    public int? CurrentPaddockId { get; set; }
    public Paddock? CurrentPaddock { get; set; }

    public string? Notes { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public List<HealthRecord> HealthRecords { get; set; } = [];
    public List<Movement> Movements { get; set; } = [];

    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? TagNumber : $"{TagNumber} ({Name})";
}

public enum AnimalSex
{
    Cow,
    Heifer,
    Bull,
    Steer,
    Calf
}

public enum AnimalStatus
{
    Active,
    Sold,
    Dead,
    Culled
}
