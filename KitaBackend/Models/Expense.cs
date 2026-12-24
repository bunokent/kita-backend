namespace KitaBackend.Models;

/// <summary>The Excel EXPENSES column.</summary>
public class Expense
{
    public long Id { get; set; }

    public long SchoolYearId { get; set; }

    public DateOnly ExpenseDate { get; set; }

    public string Particulars { get; set; } = null!;

    public decimal Amount { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
