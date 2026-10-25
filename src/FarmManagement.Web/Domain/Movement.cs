namespace FarmManagement.Web.Domain;

/// <summary>An animal moving between paddocks. A null paddock means off-farm (bought in, or sold).</summary>
public class Movement
{
    public int Id { get; set; }

    public int AnimalId { get; set; }
    public Animal Animal { get; set; } = null!;

    public int? FromPaddockId { get; set; }
    public Paddock? FromPaddock { get; set; }

    public int? ToPaddockId { get; set; }
    public Paddock? ToPaddock { get; set; }

    public DateOnly Date { get; set; }

    public string? Notes { get; set; }
}
