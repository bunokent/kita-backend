namespace KitaBackend.Models;

public class SchoolYear
{
    public long Id { get; set; }

    /// <summary>Like '2026-2027'.</summary>
    public string Label { get; set; } = null!;

    /// <summary>BEG.BALANCE from the Excel sheet.</summary>
    public decimal BeginningBalance { get; set; }

    public bool IsActive { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
