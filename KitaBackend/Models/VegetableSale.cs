namespace KitaBackend.Models;

/// <summary>A GPP vegetable sale from the Word list. Amount is the total paid, as typed.</summary>
public class VegetableSale
{
    public long Id { get; set; }

    public long SchoolYearId { get; set; }

    public DateOnly SaleDate { get; set; }

    public long VegetableId { get; set; }

    public decimal Quantity { get; set; }

    public long UnitId { get; set; }

    /// <summary>Total amount paid for this sale, as typed. Never computed from a price.</summary>
    public decimal Amount { get; set; }

    public string Purchaser { get; set; } = null!;

    public DateTimeOffset CreatedAt { get; set; }

    public Vegetable Vegetable { get; set; } = null!;

    public Unit Unit { get; set; } = null!;
}
