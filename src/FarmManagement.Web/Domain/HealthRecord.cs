using System.ComponentModel.DataAnnotations;

namespace FarmManagement.Web.Domain;

public class HealthRecord
{
    public int Id { get; set; }

    public int AnimalId { get; set; }
    public Animal Animal { get; set; } = null!;

    public DateOnly Date { get; set; }

    public HealthRecordType Type { get; set; }

    [Required, MaxLength(150)]
    public string Product { get; set; } = "";

    [MaxLength(100)]
    public string? Dose { get; set; }

    [MaxLength(100)]
    public string? AdministeredBy { get; set; }

    /// <summary>Meat withholding period in days; the animal must not go to slaughter until it has passed.</summary>
    [Range(0, 3650)]
    public int WithholdingDays { get; set; }

    public string? Notes { get; set; }

    public DateOnly WithholdingUntil => Date.AddDays(WithholdingDays);

    public bool IsInWithholding(DateOnly today) => WithholdingDays > 0 && today < WithholdingUntil;
}

public enum HealthRecordType
{
    Vaccination,
    Drench,
    Treatment,
    VetVisit,
    Other
}
