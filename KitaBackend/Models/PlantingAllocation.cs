namespace KitaBackend.Models;

/// <summary>
/// How many plants of a planting currently sit in one status. A planting of
/// 10 plots that loses 5 to failure and moves 3 to growing holds three rows:
/// growing 3, failed 5 (and none for planted). Quantities are only moved
/// forward through the growth stages via the move endpoint.
/// </summary>
public class PlantingAllocation
{
    public long Id { get; set; }

    public long PlantingId { get; set; }

    /// <summary>planted, growing, harvesting, finished, or failed.</summary>
    public string Status { get; set; } = null!;

    /// <summary>How many plants are in this status, in the planting's unit (pc or plot).</summary>
    public decimal Quantity { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Planting Planting { get; set; } = null!;
}