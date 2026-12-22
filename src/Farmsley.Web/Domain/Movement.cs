namespace Farmsley.Web.Domain;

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

    /// <summary>
    /// When the move was recorded (UTC): on the phone for offline moves, otherwise on the server. With <see cref="Date"/>,
    /// it decides which of an animal's moves is the latest, so a move synced late doesn't undo a newer one.
    /// </summary>
    public DateTime RecordedAt { get; set; } = DateTime.UtcNow;

    public string? Notes { get; set; }

    /// <summary>
    /// Set by the phone when this was recorded offline, so a sync that's sent twice (e.g. retried on bad signal) can't
    /// add it twice, and so other offline entries can refer to it before it has a server id. Null if entered online.
    /// </summary>
    public Guid? OfflineId { get; set; }
}
