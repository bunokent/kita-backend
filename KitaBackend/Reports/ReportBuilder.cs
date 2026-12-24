using System.Globalization;
using KitaBackend.Dtos;

namespace KitaBackend.Reports;

/// <summary>
/// All report maths lives here. Every method takes plain in-memory rows so the
/// calculations can be tested without a database. Controllers only load and call.
/// </summary>
public static class ReportBuilder
{
    public const string FeedingNote = "30% of Harvested Vegetables is for feeding.";

    // --- Input shapes (no EF types) ---

    public record OtherIncomeInput(DateOnly Date, string Particulars, decimal Amount);

    public record SaleInput(DateOnly Date, decimal Amount);

    public record ExpenseInput(DateOnly Date, string Particulars, decimal Amount);

    public record SaleByVegetableInput(
        string VegetableName, string UnitName, string UnitAbbreviation,
        decimal Quantity, decimal Amount);

    public record PlantingInput(
        long Id, string VegetableName, string? Location,
        DateOnly PlantedOn, DateOnly? ExpectedHarvestOn, string Status);

    // --- School year helpers ---

    /// <summary>Parses a label like '2026-2027' into the June 1 – May 31 range.</summary>
    public static (DateOnly Start, DateOnly End) RangeFor(string label)
    {
        var (startYear, _) = ParseLabel(label);
        return (new DateOnly(startYear, 6, 1), new DateOnly(startYear + 1, 5, 31));
    }

    /// <summary>Returns the twelve month keys (June to May) of the school year, e.g. '2026-06'.</summary>
    public static List<string> MonthKeys(string label)
    {
        var (startYear, _) = ParseLabel(label);
        var keys = new List<string>(12);
        for (var i = 0; i < 12; i++)
        {
            var month = 6 + i;
            var year = startYear;
            if (month > 12)
            {
                month -= 12;
                year += 1;
            }
            keys.Add($"{year:D4}-{month:D2}");
        }
        return keys;
    }

    private static (int StartYear, int EndYear) ParseLabel(string label)
    {
        var parts = label.Split('-');
        if (parts.Length != 2
            || !int.TryParse(parts[0], out var startYear)
            || !int.TryParse(parts[1], out var endYear))
        {
            throw new ArgumentException($"Cannot read the school year label '{label}'. Use a label like '2026-2027'.", nameof(label));
        }
        return (startYear, endYear);
    }

    // --- 6.1 Summary (matches SUMMARY OF INCOME & EXPENSES) ---

    /// <summary>
    /// Build rule: beginning balance row first, then other incomes by date, then one
    /// 'GPP Income &lt;Month&gt;' row per month that has sales (dated the last day of that
    /// month), then expenses by date. Totals are always calculated, never stored.
    /// </summary>
    public static SummaryReportDto BuildSummary(
        string schoolYearLabel,
        decimal beginningBalance,
        IEnumerable<OtherIncomeInput> otherIncomes,
        IEnumerable<SaleInput> sales,
        IEnumerable<ExpenseInput> expenses,
        PersonDto preparedBy,
        IReadOnlyList<PersonDto> approvedBy)
    {
        var rows = new List<SummaryRowDto>
        {
            new(null, "BEG.BALANCE", beginningBalance, null),
        };

        foreach (var income in otherIncomes.OrderBy(x => x.Date).ThenBy(x => x.Particulars))
        {
            rows.Add(new SummaryRowDto(income.Date, income.Particulars, income.Amount, null));
        }

        foreach (var group in sales.GroupBy(x => MonthKey(x.Date)).OrderBy(g => g.Key))
        {
            var monthDate = DateOnly.ParseExact(group.Key + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var lastDay = new DateOnly(monthDate.Year, monthDate.Month, DateTime.DaysInMonth(monthDate.Year, monthDate.Month));
            var label = monthDate.ToString("MMMM", CultureInfo.InvariantCulture);
            rows.Add(new SummaryRowDto(lastDay, $"GPP Income {label}", group.Sum(x => x.Amount), null));
        }

        foreach (var expense in expenses.OrderBy(x => x.Date).ThenBy(x => x.Particulars))
        {
            rows.Add(new SummaryRowDto(expense.Date, expense.Particulars, null, expense.Amount));
        }

        var totalIncome = rows.Sum(r => r.Income ?? 0m);
        var totalExpense = rows.Sum(r => r.Expense ?? 0m);

        return new SummaryReportDto(
            schoolYearLabel,
            rows,
            totalIncome,
            totalExpense,
            totalIncome - totalExpense,
            preparedBy,
            [.. approvedBy]);
    }

    // --- 6.2 Monthly income ---

    /// <summary>Lists every month from June to May, with 0 when there are no sales.</summary>
    public static MonthlyIncomeReportDto BuildMonthlyIncome(string schoolYearLabel, IEnumerable<SaleInput> sales)
    {
        var byMonth = sales
            .GroupBy(x => MonthKey(x.Date))
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

        var months = MonthKeys(schoolYearLabel)
            .Select(key =>
            {
                var date = DateOnly.ParseExact(key + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture);
                return new MonthlyIncomeRowDto(
                    key,
                    date.ToString("MMMM", CultureInfo.InvariantCulture),
                    byMonth.TryGetValue(key, out var total) ? total : 0m);
            })
            .ToList();

        return new MonthlyIncomeReportDto(schoolYearLabel, months, months.Sum(m => m.Total), FeedingNote);
    }

    // --- 6.3 Sales by vegetable ---

    /// <summary>One line per vegetable and unit (kg and g are never mixed). Sorted by amount descending.</summary>
    public static SalesByVegetableReportDto BuildSalesByVegetable(
        string schoolYearLabel, IEnumerable<SaleByVegetableInput> sales)
    {
        var items = sales
            .GroupBy(x => new { x.VegetableName, x.UnitName, x.UnitAbbreviation })
            .Select(g => new SalesByVegetableRowDto(
                g.Key.VegetableName,
                g.Key.UnitName,
                g.Key.UnitAbbreviation,
                g.Count(),
                g.Sum(x => x.Quantity),
                g.Sum(x => x.Amount)))
            .OrderByDescending(x => x.TotalAmount)
            .ToList();

        return new SalesByVegetableReportDto(schoolYearLabel, items);
    }

    // --- 6.4 Planting status ---

    public static PlantingStatusReportDto BuildPlantingStatus(
        string schoolYearLabel,
        IEnumerable<PlantingInput> plantings,
        bool includeClosed,
        DateOnly today)
    {
        var all = plantings.ToList();

        var counts = new PlantingCountsDto(
            all.Count(x => x.Status == Models.Planting.StatusPlanted),
            all.Count(x => x.Status == Models.Planting.StatusGrowing),
            all.Count(x => x.Status == Models.Planting.StatusHarvesting),
            all.Count(x => x.Status == Models.Planting.StatusFinished),
            all.Count(x => x.Status == Models.Planting.StatusFailed));

        var visible = includeClosed
            ? all
            : all.Where(x => x.Status != Models.Planting.StatusFinished && x.Status != Models.Planting.StatusFailed);

        var items = visible
            .Select(x => new PlantingStatusItemDto(
                x.Id,
                x.VegetableName,
                x.Location,
                x.PlantedOn,
                x.ExpectedHarvestOn,
                x.Status,
                Math.Max(0, (today.DayNumber - x.PlantedOn.DayNumber))))
            .OrderBy(x => x.PlantedOn)
            .ToList();

        return new PlantingStatusReportDto(schoolYearLabel, counts, items);
    }

    private static string MonthKey(DateOnly date) => $"{date:yyyy-MM}";
}
