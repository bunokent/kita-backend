namespace KitaBackend.Models;

/// <summary>Prize, bank interest, donation: the Excel INCOME column minus vegetable sales.</summary>
public class OtherIncome
{
    public long Id { get; set; }

    public long SchoolYearId { get; set; }

    public DateOnly IncomeDate { get; set; }

    public string Particulars { get; set; } = null!;

    public decimal Amount { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
