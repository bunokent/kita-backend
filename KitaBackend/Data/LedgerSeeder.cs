using System.Globalization;
using KitaBackend.Models;
using Microsoft.EntityFrameworkCore;

namespace KitaBackend.Data;

/// <summary>Seeds the S.Y. 2026-2027 ledger from the coordinator's own records:
/// "EXPENSES - 2026-27.xlsx" (other income and expenses) and "GPP INCOME 2026-2027"
/// (every vegetable sale line). Planting stage dates are back-computed from each
/// crop's first recorded sale. Every part runs only when its table is empty, so
/// real entries are never overwritten.</summary>
internal static class LedgerSeeder
{
    // --- Other income: the Excel INCOME column minus the vegetable sales. ---

    private static readonly (string Date, string Particulars, decimal Amount)[] OtherIncomes =
    [
        ("2026-06-30", "Bank interest", 189.77m),
        ("2026-07-15", "Prize (2nd place Provincial GPP)", 10400.00m),
        ("2026-09-30", "Bank interest", 183.15m),
    ]; // 10,772.92

    // --- Expenses: the Excel EXPENSES column, all 14 rows (total 21,396.50). ---
    // Two cells held bare date serials (46090, 46122, 46211, 46367); they decode to
    // the dates below. The March and April rows fall before the school year, so the
    // app will show its usual "outside the school year" warning on them — the sheet
    // carries them, and the coordinator can correct the dates in the app.
    // Rows the sheet leaves undated carry the date above them (ditto convention).
    // "7/29-8-4/2026" is a week of welder snacks; it is dated at the period's end.

    private static readonly (string Date, string Particulars, decimal Amount)[] Expenses =
    [
        ("2026-03-09", "Gratitude for students' welders", 1000.00m),
        ("2026-04-10", "Mower (Orly and Dave)", 600.00m),
        ("2026-06-18", "Seeds", 720.00m),
        ("2026-07-08", "Trellis Materials, Plete", 4150.00m),
        ("2026-07-29", "Seeds/Trellis Materials, Plete", 4675.00m),
        ("2026-08-04", "Snacks for SMAW trellis welder", 450.00m),
        ("2026-08-13", "Trellis Materials, Plete", 4400.00m),
        ("2026-08-13", "Twine, seeds,net, plete ni Clarino", 1050.00m),
        ("2026-08-17", "Materials for trellis, plete", 1490.00m),
        ("2026-08-23", "Red Led paint, paint brush", 888.50m),
        ("2026-08-23", "Snacks for SMAW trellis welder (August till done)", 1330.00m),
        ("2026-11-22", "Plastic cellophine", 78.00m),
        ("2026-11-27", "Snacks for students in making trellis", 150.00m),
        ("2026-12-11", "Organic Fermentation Ingredients", 415.00m),
    ];

    // --- Sales: every line of the Word income list, July to November 2026. ---
    // Amounts are the total paid, as typed; the sheet's parenthetical figures are
    // her running subtotals, not sale prices. Monthly totals: July 430, August 300,
    // September 105, October 2,235, November 2,232 — her typed November total of
    // 2,235 is ₱3 over the line items, and the lines are the source of truth.
    // Two spellings are filed under the reference list's names: "Tomatoes" is
    // "Tomato", and the 11/11 "Sili (Spada/Bell)" row goes under "Sili (Spada)".
    // Quantities follow the sheet as written: kilograms, or grams for the small
    // handfuls. "½ klo" (10/29) and the unit-less "1¾" (11/17) are read as kg.

    private static readonly (string Date, string Vegetable, decimal Quantity, string Unit, decimal Amount, string Purchaser)[] Sales =
    [
        // July — 430.00
        ("2026-07-17", "Eggplant", 1.5m, "kg", 60.00m, "Adela Buno"),
        ("2026-07-17", "Eggplant", 1.0m, "kg", 40.00m, "John Nelphi Omadlao"),
        ("2026-07-17", "Eggplant", 1.0m, "kg", 40.00m, "Alicia Buno"),
        ("2026-07-24", "Eggplant", 2.0m, "kg", 80.00m, "John Nelphi Omadlao"),
        ("2026-07-24", "Eggplant", 1.0m, "kg", 40.00m, "Alicia Buno"),
        ("2026-07-29", "Eggplant", 1.0m, "kg", 40.00m, "John Nelphi Omadlao"),
        ("2026-07-29", "Eggplant", 3.75m, "kg", 130.00m, "Canteen"),
        // August — 300.00
        ("2026-08-04", "Eggplant", 1.0m, "kg", 35.00m, "John Nelphi Omadlao"),
        ("2026-08-04", "Eggplant", 2.0m, "kg", 70.00m, "Canteen"),
        ("2026-08-07", "Eggplant", 1.0m, "kg", 35.00m, "John Nelphi Omadlao"),
        ("2026-08-07", "Eggplant", 1.0m, "kg", 35.00m, "Adela Buno"),
        ("2026-08-17", "Eggplant", 1.0m, "kg", 35.00m, "John Nelphi Omadlao"),
        ("2026-08-17", "Pepper", 0.25m, "kg", 20.00m, "Beda Buno"),
        ("2026-08-17", "Eggplant", 0.5m, "kg", 20.00m, "Beda Buno"),
        ("2026-08-27", "Okra", 0.25m, "kg", 10.00m, "Angelisa Autentico"),
        ("2026-08-27", "Eggplant", 1.0m, "kg", 25.00m, "Angelisa Autentico"),
        ("2026-08-27", "Eggplant", 0.25m, "kg", 15.00m, "Jefry Padua"),
        // September — 105.00
        ("2026-09-02", "Okra", 0.25m, "kg", 10.00m, "Jefry Padua"),
        ("2026-09-02", "Eggplant", 1.0m, "kg", 30.00m, "Canteen"),
        ("2026-09-07", "Eggplant", 1.25m, "kg", 40.00m, "Canteen"),
        ("2026-09-07", "Okra", 0.25m, "kg", 10.00m, "Canteen"),
        ("2026-09-07", "Eggplant", 0.5m, "kg", 15.00m, "Beda Buno"),
        // October — 2,235.00
        ("2026-10-06", "Upo", 1.3m, "kg", 52.00m, "Beda Buno"),
        ("2026-10-09", "Okra", 0.5m, "kg", 20.00m, "John Nelphi Omadlao"),
        ("2026-10-09", "Upo", 4m, "g", 16.00m, "Jocelyn Torrejas"),
        ("2026-10-09", "Upo", 3m, "g", 12.00m, "Enecita B. Mejor"),
        ("2026-10-09", "Eggplant", 1.0m, "kg", 40.00m, "Adela Buno"),
        ("2026-10-14", "Sili (Spada)", 0.25m, "kg", 50.00m, "Beda Buno"),
        ("2026-10-14", "Tomato", 2m, "g", 8.00m, "Beda Buno"),
        ("2026-10-14", "Sili (Atsal)", 2m, "g", 30.00m, "Beda Buno"),
        ("2026-10-14", "Sikwa", 1.0m, "kg", 30.00m, "Canteen"),
        ("2026-10-14", "Eggplant", 2.0m, "kg", 80.00m, "Canteen"),
        ("2026-10-14", "Okra", 0.25m, "kg", 10.00m, "Canteen"),
        ("2026-10-16", "Eggplant", 0.5m, "kg", 15.00m, "Adela Buno"),
        ("2026-10-16", "Okra", 0.25m, "kg", 10.00m, "Adela Buno"),
        ("2026-10-16", "Eggplant", 1.0m, "kg", 40.00m, "Gasparina Valmoria"),
        ("2026-10-16", "Eggplant", 1.0m, "kg", 40.00m, "Jeanet Borja"),
        ("2026-10-16", "Okra", 0.25m, "kg", 10.00m, "Jeanet Borja"),
        ("2026-10-16", "Sikwa", 1.5m, "kg", 45.00m, "Jeanet Borja"),
        ("2026-10-19", "Bantijong", 0.5m, "kg", 20.00m, "Marcelito Besira"),
        ("2026-10-20", "Sikwa", 0.5m, "kg", 15.00m, "Mark Junter Badinas"),
        ("2026-10-20", "Sikwa", 1.0m, "kg", 30.00m, "Sheila Cadenas"),
        ("2026-10-20", "Sikwa", 1.0m, "kg", 30.00m, "Marycel Galban"),
        ("2026-10-20", "Sikwa", 1.0m, "kg", 30.00m, "Shiela Aboyme"),
        ("2026-10-21", "Eggplant", 2.0m, "kg", 80.00m, "Canteen"),
        ("2026-10-21", "Sikwa", 2.0m, "kg", 60.00m, "Canteen"),
        ("2026-10-21", "Sili (Spada)", 0.25m, "kg", 37.00m, "Canteen"),
        ("2026-10-21", "Squash", 3.75m, "kg", 112.00m, "Canteen"),
        ("2026-10-26", "Eggplant", 1.0m, "kg", 40.00m, "Medardo de la Pena"),
        ("2026-10-26", "Squash", 2.0m, "kg", 60.00m, "Medardo de la Pena"),
        ("2026-10-26", "Okra", 0.25m, "kg", 10.00m, "Lailanie Bitoonan"),
        ("2026-10-26", "Squash", 2.5m, "kg", 75.00m, "Alicia Buno"),
        ("2026-10-26", "Eggplant", 1.0m, "kg", 40.00m, "Alicia Buno"),
        ("2026-10-26", "Squash", 4.0m, "kg", 120.00m, "Marycel Galban"),
        ("2026-10-26", "Eggplant", 2.0m, "kg", 80.00m, "Marycel Galban"),
        ("2026-10-26", "Squash", 1.8m, "kg", 54.00m, "Adela Buno"),
        ("2026-10-26", "Eggplant", 1.25m, "kg", 50.00m, "Adela Buno"),
        ("2026-10-26", "Okra", 0.25m, "kg", 11.00m, "Adela Buno"),
        ("2026-10-26", "Squash", 1.8m, "kg", 54.00m, "Joseph Auditor"),
        ("2026-10-26", "Sili (Spada)", 0.25m, "kg", 37.00m, "Joseph Auditor"),
        ("2026-10-26", "Eggplant", 1.0m, "kg", 40.00m, "Joseph Auditor"),
        ("2026-10-26", "Sili (Spada)", 0.25m, "kg", 37.00m, "Beda Buno"),
        ("2026-10-27", "Squash", 3.0m, "kg", 90.00m, "Canteen"),
        ("2026-10-27", "Squash", 3.0m, "kg", 90.00m, "Angelisa Autentico"),
        ("2026-10-29", "Eggplant", 2.5m, "kg", 100.00m, "Canteen"),
        ("2026-10-29", "Kangkong", 0.5m, "kg", 20.00m, "Beda Buno"),
        ("2026-10-29", "Eggplant", 0.5m, "kg", 20.00m, "Susana Aurestila"),
        ("2026-10-29", "Squash", 3.0m, "kg", 90.00m, "Susana Aurestila"),
        ("2026-10-29", "Squash", 3.0m, "kg", 90.00m, "Razel Cabilla"),
        ("2026-10-30", "Squash", 3.0m, "kg", 90.00m, "Canteen"),
        ("2026-10-30", "Sili (Spada)", 1m, "g", 15.00m, "Canteen"),
        // November — 2,232.00 (her sheet totals this month as 2,235.00)
        ("2026-11-03", "Okra", 0.5m, "kg", 20.00m, "Jeffry Padua"),
        ("2026-11-03", "Okra", 0.5m, "kg", 20.00m, "Nelia Crescencio"),
        ("2026-11-03", "Squash", 3.0m, "kg", 90.00m, "Venlim Buno"),
        ("2026-11-03", "Upo", 0.25m, "kg", 10.00m, "Venlim Buno"),
        ("2026-11-03", "Eggplant", 1.5m, "kg", 60.00m, "Alicia Buno"),
        ("2026-11-03", "Squash", 3.25m, "kg", 97.00m, "Canteen"),
        ("2026-11-03", "Sikwa", 2.0m, "kg", 60.00m, "Canteen"),
        ("2026-11-06", "Sili (Spada)", 0.25m, "kg", 35.00m, "Marycel Galban"),
        ("2026-11-06", "Sili (Spada)", 0.25m, "kg", 35.00m, "Pedronia Mola-an"),
        ("2026-11-06", "Okra", 0.5m, "kg", 20.00m, "Jeanette Borja"),
        ("2026-11-10", "Sikwa", 9m, "g", 27.00m, "Mark Junter Badenas"),
        ("2026-11-10", "Sikwa", 1.75m, "kg", 52.00m, "Canteen"),
        ("2026-11-11", "Squash", 2.25m, "kg", 67.00m, "Jeanette Borja"),
        ("2026-11-11", "Squash", 6.5m, "kg", 195.00m, "Canteen"),
        ("2026-11-11", "Eggplant", 1.75m, "kg", 70.00m, "Canteen"),
        ("2026-11-11", "Sili (Spada)", 0.25m, "kg", 35.00m, "Canteen"),
        ("2026-11-11", "Okra", 0.75m, "kg", 30.00m, "Canteen"),
        ("2026-11-11", "Bottle gourd", 1.0m, "kg", 40.00m, "Canteen"),
        ("2026-11-13", "Squash", 2.5m, "kg", 67.00m, "Adela Buno"),
        ("2026-11-13", "Bottle gourd", 0.75m, "kg", 30.00m, "Adela Buno"),
        ("2026-11-13", "Sponge gourd", 7m, "g", 21.00m, "Adela Buno"),
        ("2026-11-13", "Okra", 0.75m, "kg", 24.00m, "Vilma Amba"),
        ("2026-11-13", "Sponge gourd", 0.75m, "kg", 24.00m, "Josefina Pulido"),
        ("2026-11-17", "Squash", 1.75m, "kg", 52.00m, "Susana Aurestila"),
        ("2026-11-17", "Bottle gourd", 0.5m, "kg", 20.00m, "Susana Aurestila"),
        ("2026-11-17", "Squash", 4.75m, "kg", 142.00m, "Canteen"),
        ("2026-11-18", "Okra", 0.5m, "kg", 25.00m, "Jeffry Padua"),
        ("2026-11-19", "Eggplant", 1.0m, "kg", 40.00m, "Aira Mae Dumip-ig"),
        ("2026-11-19", "Squash", 2.25m, "kg", 67.00m, "Aira Mae Dumip-ig"),
        ("2026-11-19", "Squash", 2.5m, "kg", 75.00m, "Mariquita Evangelista"),
        ("2026-11-19", "Sili (Spada)", 1m, "g", 15.00m, "Canteen"),
        ("2026-11-20", "Squash", 1.9m, "kg", 57.00m, "Marycel Galban"),
        ("2026-11-20", "Okra", 3m, "g", 12.00m, "Joseph Auditor"),
        ("2026-11-23", "Squash", 2.5m, "kg", 63.00m, "Canteen"),
        ("2026-11-23", "Sponge gourd", 0.75m, "kg", 23.00m, "Ma.Sheila Cadenas"),
        ("2026-11-25", "Eggplant", 1.0m, "kg", 40.00m, "Canteen"),
        ("2026-11-25", "Okra", 0.5m, "kg", 20.00m, "Canteen"),
        ("2026-11-27", "Sponge gourd", 2.0m, "kg", 60.00m, "Canteen"),
        ("2026-11-27", "Sili (Spada)", 0.25m, "kg", 37.00m, "Canteen"),
        ("2026-11-27", "Sili (Spada)", 2.3m, "g", 35.00m, "Jeffry Padua"),
        ("2026-11-27", "Okra", 0.25m, "kg", 15.00m, "Jeffry Padua"),
        ("2026-11-27", "Eggplant", 2.0m, "kg", 80.00m, "Nelia Crescencio"),
        ("2026-11-27", "Squash", 5.25m, "kg", 160.00m, "John Nelphi Omadlao"),
        ("2026-11-27", "Eggplant", 1.0m, "kg", 40.00m, "John Nelphi Omadlao"),
        ("2026-11-27", "Okra", 0.5m, "kg", 25.00m, "Vilma Amba"),
    ]; // 116 rows, 5,302.00

    // --- Plantings: one per crop sold, with the stage dates back-computed from
    // the harvest record. The ledger says when vegetables were sold, not when they
    // were planted, so each crop is timed from its first sale: harvesting opens a
    // day or two before that sale, planted-on sits a typical days-to-first-harvest
    // before the opening (per crop — kangkong is fast, sili and tomato are slow),
    // and growing begins in between. Plant counts are estimates too; the sheet
    // records sales, not plants. Everything is editable in the app once real. ---

    private sealed record PlantingRow(
        string Vegetable, DateOnly PlantedOn, DateOnly GrowingOn, DateOnly HarvestingOn,
        decimal Plants, string Location);

    private static readonly PlantingRow[] Plantings =
    [
        new("Eggplant", new(2026, 6, 1), new(2026, 6, 22), new(2026, 7, 15), 20m, "Plot 1"), // first sale 7/17; ~6 weeks to fruit
        new("Pepper", new(2026, 6, 8), new(2026, 7, 1), new(2026, 8, 15), 12m, "Plot 2"), // first sale 8/17
        new("Okra", new(2026, 7, 1), new(2026, 7, 20), new(2026, 8, 26), 25m, "Plot 3"), // first sale 8/27
        new("Upo", new(2026, 8, 1), new(2026, 8, 22), new(2026, 10, 4), 8m, "Trellis A"), // first sale 10/6
        new("Sikwa", new(2026, 8, 12), new(2026, 9, 1), new(2026, 10, 12), 6m, "Trellis A"), // first sale 10/14
        new("Sili (Spada)", new(2026, 7, 25), new(2026, 8, 16), new(2026, 10, 12), 15m, "Plot 4"), // first sale 10/14
        new("Sili (Atsal)", new(2026, 7, 20), new(2026, 8, 11), new(2026, 10, 11), 10m, "Plot 5"), // first sale 10/14
        new("Tomato", new(2026, 7, 20), new(2026, 8, 10), new(2026, 10, 12), 10m, "Plot 6"), // first sale 10/14
        new("Bantijong", new(2026, 8, 8), new(2026, 8, 29), new(2026, 10, 17), 6m, "Trellis B"), // first sale 10/19
        new("Squash", new(2026, 8, 22), new(2026, 9, 12), new(2026, 10, 20), 10m, "Plot 7"), // first sale 10/21
        new("Kangkong", new(2026, 9, 22), new(2026, 10, 2), new(2026, 10, 28), 40m, "Plot 8"), // first sale 10/29; leafy and fast
        new("Bottle gourd", new(2026, 8, 28), new(2026, 9, 18), new(2026, 11, 9), 8m, "Trellis B"), // first sale 11/11
        new("Sponge gourd", new(2026, 9, 5), new(2026, 9, 26), new(2026, 11, 11), 8m, "Trellis B"), // first sale 11/13
    ];

    public static async Task SeedAsync(AppDbContext db, long schoolYearId, ILogger logger)
    {
        var vegetableIds = await db.Vegetables.AsNoTracking().ToDictionaryAsync(v => v.Name, v => v.Id);
        var unitIds = await db.Units.AsNoTracking().ToDictionaryAsync(u => u.Abbreviation, u => u.Id);

        if (!await db.OtherIncomes.AnyAsync())
        {
            foreach (var (date, particulars, amount) in OtherIncomes)
            {
                db.OtherIncomes.Add(new OtherIncome
                {
                    SchoolYearId = schoolYearId,
                    IncomeDate = D(date),
                    Particulars = particulars,
                    Amount = amount,
                });
            }

            await db.SaveChangesAsync();
            logger.LogInformation(
                "Seeded {Count} other income rows totalling {Total}.",
                OtherIncomes.Length, OtherIncomes.Sum(r => r.Amount));
        }

        if (!await db.Expenses.AnyAsync())
        {
            foreach (var (date, particulars, amount) in Expenses)
            {
                db.Expenses.Add(new Expense
                {
                    SchoolYearId = schoolYearId,
                    ExpenseDate = D(date),
                    Particulars = particulars,
                    Amount = amount,
                });
            }

            await db.SaveChangesAsync();
            logger.LogInformation(
                "Seeded {Count} expenses totalling {Total}.",
                Expenses.Length, Expenses.Sum(r => r.Amount));
        }

        if (!await db.VegetableSales.AnyAsync())
        {
            var sales = new List<VegetableSale>();
            foreach (var (date, vegetable, quantity, unit, amount, purchaser) in Sales)
            {
                if (!vegetableIds.TryGetValue(vegetable, out var vegetableId) ||
                    !unitIds.TryGetValue(unit, out var unitId))
                {
                    logger.LogWarning(
                        "Skipped the {Vegetable} sale on {Date}: the reference list is missing it.",
                        vegetable, date);
                    continue;
                }

                sales.Add(new VegetableSale
                {
                    SchoolYearId = schoolYearId,
                    SaleDate = D(date),
                    VegetableId = vegetableId,
                    Quantity = quantity,
                    UnitId = unitId,
                    Amount = amount,
                    Purchaser = purchaser,
                });
            }

            db.VegetableSales.AddRange(sales);
            await db.SaveChangesAsync();
            logger.LogInformation(
                "Seeded {Count} vegetable sales totalling {Total}.",
                sales.Count, sales.Sum(s => s.Amount));
        }

        if (!await db.Plantings.AnyAsync())
        {
            var seeded = new List<(Planting Planting, PlantingRow Row)>();
            foreach (var row in Plantings)
            {
                if (!vegetableIds.TryGetValue(row.Vegetable, out var vegetableId))
                {
                    logger.LogWarning(
                        "Skipped the {Vegetable} planting: the reference list is missing it.", row.Vegetable);
                    continue;
                }

                var planting = new Planting
                {
                    SchoolYearId = schoolYearId,
                    VegetableId = vegetableId,
                    PlantedOn = row.PlantedOn,
                    Location = row.Location,
                    Quantity = row.Plants,
                    Unit = "pc",
                    // Every crop was still being sold at the end of the ledger,
                    // so each planting sits at the harvesting stage.
                    Status = Planting.StatusHarvesting,
                    CreatedAt = At(row.PlantedOn),
                    UpdatedAt = At(row.HarvestingOn),
                };
                db.Plantings.Add(planting);
                seeded.Add((planting, row));
            }

            await db.SaveChangesAsync(); // the history and allocation rows need planting Ids

            foreach (var (planting, row) in seeded)
            {
                db.PlantingStatusHistories.AddRange(
                    new PlantingStatusHistory
                    {
                        PlantingId = planting.Id,
                        Status = Planting.StatusPlanted,
                        Quantity = row.Plants,
                        Unit = "pc",
                        ChangedAt = At(row.PlantedOn),
                    },
                    new PlantingStatusHistory
                    {
                        PlantingId = planting.Id,
                        Status = Planting.StatusGrowing,
                        Quantity = row.Plants,
                        Unit = "pc",
                        Notes = "Moved from planted",
                        ChangedAt = At(row.GrowingOn),
                    },
                    new PlantingStatusHistory
                    {
                        PlantingId = planting.Id,
                        Status = Planting.StatusHarvesting,
                        Quantity = row.Plants,
                        Unit = "pc",
                        Notes = "Moved from growing",
                        ChangedAt = At(row.HarvestingOn),
                    });

                db.PlantingAllocations.Add(new PlantingAllocation
                {
                    PlantingId = planting.Id,
                    Status = Planting.StatusHarvesting,
                    Quantity = row.Plants,
                    UpdatedAt = At(row.HarvestingOn),
                });
            }

            await db.SaveChangesAsync();
            logger.LogInformation(
                "Seeded {Count} plantings at the harvesting stage, with stage history back-computed from the harvest dates.",
                seeded.Count);
        }
    }

    private static DateOnly D(string value) => DateOnly.Parse(value, CultureInfo.InvariantCulture);

    private static DateTimeOffset At(DateOnly date) =>
        new(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
}
