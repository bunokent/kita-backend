using KitaBackend.Reports;

namespace KitaBackend.Dtos;

/// <summary>Shared helper: dates outside the school year get a warning, never a rejection.</summary>
public static class DateWarnings
{
    public static List<string>? For(string schoolYearLabel, DateOnly date)
    {
        var (start, end) = ReportBuilder.RangeFor(schoolYearLabel);
        if (date >= start && date <= end)
        {
            return null;
        }

        return
        [
            $"Date {date:yyyy-MM-dd} is outside the school year " +
            $"{start:yyyy-MM-dd} to {end:yyyy-MM-dd}. Check the date.",
        ];
    }
}

public record VegetableSaleDto(
    long Id,
    long SchoolYearId,
    DateOnly SaleDate,
    long VegetableId,
    string VegetableName,
    decimal Quantity,
    long UnitId,
    string UnitName,
    string UnitAbbreviation,
    decimal Amount,
    string Purchaser,
    List<string>? Warnings);

public record VegetableSaleRequest(
    long SchoolYearId,
    DateOnly SaleDate,
    long VegetableId,
    decimal Quantity,
    long UnitId,
    decimal Amount,
    string Purchaser);

public record OtherIncomeDto(
    long Id,
    long SchoolYearId,
    DateOnly IncomeDate,
    string Particulars,
    decimal Amount,
    List<string>? Warnings);

public record OtherIncomeRequest(
    long SchoolYearId,
    DateOnly IncomeDate,
    string Particulars,
    decimal Amount);

public record ExpenseDto(
    long Id,
    long SchoolYearId,
    DateOnly ExpenseDate,
    string Particulars,
    decimal Amount,
    List<string>? Warnings);

public record ExpenseRequest(
    long SchoolYearId,
    DateOnly ExpenseDate,
    string Particulars,
    decimal Amount);
