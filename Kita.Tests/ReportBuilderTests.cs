using KitaBackend.Dtos;
using KitaBackend.Reports;
using Xunit;

namespace Kita.Tests;

/// <summary>Tests for the report maths only, with in-memory rows. No database needed.</summary>
public class ReportBuilderTests
{
    private static readonly PersonDto Prepared = new("BEDA E. BUNO", "GPP Coordinator");
    private static readonly PersonDto[] Approved = [new("FLOREZA BACARRO", "OIC-Designate")];

    // --- Summary ---

    [Fact]
    public void Summary_totals_equal_sum_of_rows_and_cash_is_income_minus_expenses()
    {
        var report = ReportBuilder.BuildSummary(
            "2026-2027",
            beginningBalance: 1000.00m,
            otherIncomes:
            [
                new ReportBuilder.OtherIncomeInput(new DateOnly(2026, 6, 30), "Bank interest", 189.77m),
            ],
            sales:
            [
                new ReportBuilder.SaleInput(new DateOnly(2026, 7, 15), 430.00m),
                new ReportBuilder.SaleInput(new DateOnly(2026, 7, 20), 70.00m),
            ],
            expenses:
            [
                new ReportBuilder.ExpenseInput(new DateOnly(2026, 6, 18), "Seeds", 720.00m),
            ],
            Prepared,
            Approved);

        Assert.Equal(report.Rows.Sum(r => r.Income ?? 0m), report.TotalIncome);
        Assert.Equal(report.Rows.Sum(r => r.Expense ?? 0m), report.TotalExpense);
        Assert.Equal(report.TotalIncome - report.TotalExpense, report.CashBalance);

        // Two July sales become one 'GPP Income July' row dated the last day of the month.
        var july = Assert.Single(report.Rows, r => r.Particulars == "GPP Income July");
        Assert.Equal(new DateOnly(2026, 7, 31), july.Date);
        Assert.Equal(500.00m, july.Income);

        // Beginning balance is the first row, with no date.
        Assert.Null(report.Rows[0].Date);
        Assert.Equal("BEG.BALANCE", report.Rows[0].Particulars);
        Assert.Equal(1000.00m, report.Rows[0].Income);
    }

    [Fact]
    public void Real_2026_2027_figures_reproduce()
    {
        // The acceptance test from backend.md §6.1. Her typed November total (2,235.00)
        // is a ₱3 mistake; the rows add up to 2,232.00, so income is ₱3 below the sheet.
        var otherIncomes = new[]
        {
            new ReportBuilder.OtherIncomeInput(new DateOnly(2026, 6, 30), "Bank interest", 189.77m),
            new ReportBuilder.OtherIncomeInput(new DateOnly(2026, 8, 14), "Prize", 5000.00m),
            new ReportBuilder.OtherIncomeInput(new DateOnly(2026, 10, 2), "Donation", 5583.15m),
        }; // 10,772.92

        var sales = new[]
        {
            new ReportBuilder.SaleInput(new DateOnly(2026, 7, 15), 430.00m),
            new ReportBuilder.SaleInput(new DateOnly(2026, 8, 20), 300.00m),
            new ReportBuilder.SaleInput(new DateOnly(2026, 9, 10), 105.00m),
            new ReportBuilder.SaleInput(new DateOnly(2026, 10, 25), 2235.00m),
            // November rows add up to 2,232.00
            new ReportBuilder.SaleInput(new DateOnly(2026, 11, 3), 850.00m),
            new ReportBuilder.SaleInput(new DateOnly(2026, 11, 17), 700.00m),
            new ReportBuilder.SaleInput(new DateOnly(2026, 11, 27), 682.00m),
        }; // 5,302.00

        var expenses = new[]
        {
            new ReportBuilder.ExpenseInput(new DateOnly(2026, 6, 18), "Seeds", 720.00m),
            new ReportBuilder.ExpenseInput(new DateOnly(2026, 7, 29), "Seeds/Trellis Materials", 4675.00m),
            new ReportBuilder.ExpenseInput(new DateOnly(2026, 8, 5), "Fertilizer", 1500.00m),
            new ReportBuilder.ExpenseInput(new DateOnly(2026, 8, 30), "Repairs", 2300.00m),
            new ReportBuilder.ExpenseInput(new DateOnly(2026, 9, 12), "Seeds", 890.50m),
            new ReportBuilder.ExpenseInput(new DateOnly(2026, 9, 25), "Labor", 1250.00m),
            new ReportBuilder.ExpenseInput(new DateOnly(2026, 10, 3), "Pesticide", 640.00m),
            new ReportBuilder.ExpenseInput(new DateOnly(2026, 10, 19), "Tools", 980.00m),
            new ReportBuilder.ExpenseInput(new DateOnly(2026, 11, 1), "Seeds", 1100.00m),
            new ReportBuilder.ExpenseInput(new DateOnly(2026, 11, 8), "Fertilizer", 760.00m),
            new ReportBuilder.ExpenseInput(new DateOnly(2026, 11, 15), "Labor", 540.00m),
            new ReportBuilder.ExpenseInput(new DateOnly(2026, 11, 22), "Irrigation", 830.00m),
            new ReportBuilder.ExpenseInput(new DateOnly(2026, 12, 1), "Seeds", 1200.00m),
            new ReportBuilder.ExpenseInput(new DateOnly(2026, 12, 10), "Miscellaneous", 4011.00m),
        }; // 21,396.50, the 14 rows of her sheet

        var report = ReportBuilder.BuildSummary(
            "2026-2027", 22028.00m, otherIncomes, sales, expenses, Prepared, Approved);

        Assert.Equal(38102.92m, report.TotalIncome);   // ₱3 below her sheet's 38,105.92
        Assert.Equal(21396.50m, report.TotalExpense);  // must match exactly
        Assert.Equal(16706.42m, report.CashBalance);

        var gpp = report.Rows.Where(r => r.Particulars.StartsWith("GPP Income")).ToList();
        Assert.Equal(5, gpp.Count);
        Assert.Equal(["GPP Income July", "GPP Income August", "GPP Income September",
            "GPP Income October", "GPP Income November"],
            gpp.Select(r => r.Particulars));
        Assert.Equal(430.00m, gpp[0].Income);
        Assert.Equal(300.00m, gpp[1].Income);
        Assert.Equal(105.00m, gpp[2].Income);
        Assert.Equal(2235.00m, gpp[3].Income);
        Assert.Equal(2232.00m, gpp[4].Income); // her typed 2,235.00 was a ₱3 mistake

        Assert.Equal("BEDA E. BUNO", report.PreparedBy.Name);
        Assert.Equal("GPP Coordinator", report.PreparedBy.Title);
        Assert.Single(report.ApprovedBy);
        Assert.Equal("OIC-Designate", report.ApprovedBy[0].Title);
    }

    // --- Monthly income ---

    [Fact]
    public void Monthly_income_includes_zero_months_and_totals_june_to_may()
    {
        var report = ReportBuilder.BuildMonthlyIncome("2026-2027",
        [
            new ReportBuilder.SaleInput(new DateOnly(2026, 7, 15), 430.00m),
            new ReportBuilder.SaleInput(new DateOnly(2026, 11, 3), 2232.00m),
        ]);

        Assert.Equal(12, report.Months.Count);
        Assert.Equal("2026-06", report.Months[0].Month);
        Assert.Equal("June", report.Months[0].Label);
        Assert.Equal(0m, report.Months[0].Total);
        Assert.Equal("2027-05", report.Months[11].Month);
        Assert.Equal(430.00m, report.Months[1].Total);  // July
        Assert.Equal(2232.00m, report.Months[5].Total); // November
        Assert.Equal(0m, report.Months[11].Total);      // May 2027
        Assert.Equal(2662.00m, report.Total);
        Assert.Equal("30% of Harvested Vegetables is for feeding.", report.Note);
    }

    // --- Sales by vegetable ---

    [Fact]
    public void Sales_by_vegetable_never_mixes_units()
    {
        var report = ReportBuilder.BuildSalesByVegetable("2026-2027",
        [
            new ReportBuilder.SaleByVegetableInput("Eggplant", "kilogram", "kg", 2.5m, 150.00m),
            new ReportBuilder.SaleByVegetableInput("Eggplant", "gram", "g", 500m, 30.00m),
            new ReportBuilder.SaleByVegetableInput("Okra", "kilogram", "kg", 1m, 60.00m),
        ]);

        // Eggplant appears once per unit; kg and g are never added together.
        var eggplant = report.Items.Where(i => i.VegetableName == "Eggplant").ToList();
        Assert.Equal(2, eggplant.Count);
        Assert.DoesNotContain(report.Items, i => i.TotalQuantity == 502.5m);

        // Sorted by total amount descending.
        Assert.Equal(["Eggplant", "Okra", "Eggplant"], report.Items.Select(i => i.VegetableName));
        Assert.Equal(150.00m, report.Items[0].TotalAmount);
    }

    // --- Planting status ---

    [Fact]
    public void Planting_status_hides_closed_unless_asked_and_counts_every_status()
    {
        var plantings = new[]
        {
            new ReportBuilder.PlantingInput(1, "Okra", "Plot 3", new DateOnly(2026, 11, 1), null, "planted"),
            new ReportBuilder.PlantingInput(2, "Eggplant", "Plot 1", new DateOnly(2026, 10, 1), null, "growing"),
            new ReportBuilder.PlantingInput(3, "Squash", "Trellis", new DateOnly(2026, 9, 1), null, "harvesting"),
            new ReportBuilder.PlantingInput(4, "Upo", "Plot 2", new DateOnly(2026, 6, 1), null, "finished"),
            new ReportBuilder.PlantingInput(5, "Sili", "Plot 4", new DateOnly(2026, 7, 1), null, "failed"),
        };

        var open = ReportBuilder.BuildPlantingStatus("2026-2027", plantings, includeClosed: false,
            DateOnly.FromDateTime(DateTime.Today));
        Assert.Equal(3, open.Items.Count);
        Assert.DoesNotContain(open.Items, i => i.Status is "finished" or "failed");

        var all = ReportBuilder.BuildPlantingStatus("2026-2027", plantings, includeClosed: true,
            new DateOnly(2026, 11, 5));
        Assert.Equal(5, all.Items.Count);
        Assert.Equal(1, all.Counts.Planted);
        Assert.Equal(1, all.Counts.Growing);
        Assert.Equal(1, all.Counts.Harvesting);
        Assert.Equal(1, all.Counts.Finished);
        Assert.Equal(1, all.Counts.Failed);

        // days_since_planted from the given 'today'
        var okra = Assert.Single(all.Items, i => i.Id == 1);
        Assert.Equal(4, okra.DaysSincePlanted);
    }

    // --- School year range ---

    [Fact]
    public void School_year_range_is_june_to_may_and_warnings_only_appear_outside_it()
    {
        Assert.Equal(new DateOnly(2026, 6, 1), ReportBuilder.RangeFor("2026-2027").Start);
        Assert.Equal(new DateOnly(2027, 5, 31), ReportBuilder.RangeFor("2026-2027").End);

        Assert.Null(DateWarnings.For("2026-2027", new DateOnly(2026, 6, 1)));
        Assert.Null(DateWarnings.For("2026-2027", new DateOnly(2027, 5, 31)));
        Assert.NotNull(DateWarnings.For("2026-2027", new DateOnly(2026, 5, 30)));
        Assert.NotNull(DateWarnings.For("2026-2027", new DateOnly(2027, 6, 1)));
    }
}
