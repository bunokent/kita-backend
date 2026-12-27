namespace KitaBackend.Models;

/// <summary>One planting. Status is updated in place; there is no history table.</summary>
public class Planting
{
    public const string StatusPlanted = "planted";
    public const string StatusGrowing = "growing";
    public const string StatusHarvesting = "harvesting";
    public const string StatusFinished = "finished";
    public const string StatusFailed = "failed";

    public static readonly string[] AllowedStatuses =
        [StatusPlanted, StatusGrowing, StatusHarvesting, StatusFinished, StatusFailed];

    public long Id { get; set; }

    public long SchoolYearId { get; set; }

    public long VegetableId { get; set; }

    public DateOnly PlantedOn { get; set; }

    /// <summary>Like 'Plot 3' or 'Trellis A'. Optional.</summary>
    public string? Location { get; set; }

    /// <summary>Current quantity of plants (pieces or plots). Optional.</summary>
    public decimal? Quantity { get; set; }

    /// <summary>Unit for the planting quantity: "pc" (piece) or "plot".</summary>
    public string? Unit { get; set; }

    public DateOnly? ExpectedHarvestOn { get; set; }

    public string Status { get; set; } = StatusPlanted;

    public string? Notes { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Vegetable Vegetable { get; set; } = null!;
}
