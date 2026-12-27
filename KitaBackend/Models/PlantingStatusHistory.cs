namespace KitaBackend.Models;

/// <summary>
/// Tracks the status progression of a planting over time. Each status change creates a new record.
/// </summary>
public class PlantingStatusHistory
{
    public long Id { get; set; }

    public long PlantingId { get; set; }

    /// <summary>The status at this point in time (planted, growing, harvesting, finished, failed).</summary>
    public string Status { get; set; } = null!;

    /// <summary>How many plants were in this status (pieces or plots).</summary>
    public decimal? Quantity { get; set; }

    /// <summary>Unit for the quantity: "pc" (piece) or "plot".</summary>
    public string? Unit { get; set; }

    /// <summary>Optional note about why the status changed.</summary>
    public string? Notes { get; set; }

    /// <summary>When this status was recorded.</summary>
    public DateTimeOffset ChangedAt { get; set; }

    public Planting Planting { get; set; } = null!;
}