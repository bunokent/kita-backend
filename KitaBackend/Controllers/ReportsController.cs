using KitaBackend.Data;
using KitaBackend.Dtos;
using KitaBackend.Reports;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KitaBackend.Controllers;

/// <summary>Read-only reports. All the maths lives in Reports/ReportBuilder.cs; this only loads rows.</summary>
[ApiController]
[Route("api/reports/{schoolYearId:long}")]
public class ReportsController(AppDbContext db, IConfiguration config) : ControllerBase
{
    /// <summary>The Excel layout: SUMMARY OF INCOME &amp; EXPENSES.</summary>
    [HttpGet("summary")]
    public async Task<IActionResult> Summary(long schoolYearId)
    {
        var year = await db.SchoolYears.AsNoTracking().SingleOrDefaultAsync(y => y.Id == schoolYearId);
        if (year is null)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = "School year not found." });
        }

        var otherIncomes = await db.OtherIncomes.AsNoTracking()
            .Where(i => i.SchoolYearId == schoolYearId)
            .Select(i => new ReportBuilder.OtherIncomeInput(i.IncomeDate, i.Particulars, i.Amount))
            .ToListAsync();

        var sales = await db.VegetableSales.AsNoTracking()
            .Where(s => s.SchoolYearId == schoolYearId)
            .Select(s => new ReportBuilder.SaleInput(s.SaleDate, s.Amount))
            .ToListAsync();

        var expenses = await db.Expenses.AsNoTracking()
            .Where(e => e.SchoolYearId == schoolYearId)
            .Select(e => new ReportBuilder.ExpenseInput(e.ExpenseDate, e.Particulars, e.Amount))
            .ToListAsync();

        // The Signatures tab is the source of truth for the printed blocks; the
        // appsettings Report section is only the fallback while the table is empty.
        var signatureRows = await db.Signatures.AsNoTracking()
            .OrderBy(s => s.Id)
            .ToListAsync();
        var config = Signatures();

        List<SignatureEntryDto> entries;
        PersonDto preparedBy;
        List<PersonDto> approvedBy;

        if (signatureRows.Count > 0)
        {
            entries = [.. signatureRows.Select(s => new SignatureEntryDto(s.Label, s.Name, s.Position))];
            var prepared = signatureRows.FirstOrDefault(s =>
                s.Label.StartsWith("prepared", StringComparison.OrdinalIgnoreCase));
            preparedBy = prepared is not null
                ? new PersonDto(prepared.Name, prepared.Position)
                : config.PreparedBy;
            approvedBy = [.. signatureRows
                .Where(s => s.Label.StartsWith("approved", StringComparison.OrdinalIgnoreCase))
                .Select(s => new PersonDto(s.Name, s.Position))];
        }
        else
        {
            preparedBy = config.PreparedBy;
            approvedBy = config.ApprovedBy;
            entries = [];
            if (!string.IsNullOrWhiteSpace(config.PreparedBy.Name))
            {
                entries.Add(new SignatureEntryDto("Prepared by", config.PreparedBy.Name, config.PreparedBy.Title));
            }
            foreach (var approved in config.ApprovedBy)
            {
                entries.Add(new SignatureEntryDto("Approved by", approved.Name, approved.Title));
            }
        }

        var report = ReportBuilder.BuildSummary(
            year.Label, year.BeginningBalance, otherIncomes, sales, expenses,
            preparedBy, approvedBy);

        return Ok(report with { Signatures = entries });
    }

    /// <summary>The Word 'Month / Income' table, June to May with zero months included.</summary>
    [HttpGet("monthly-income")]
    public async Task<IActionResult> MonthlyIncome(long schoolYearId)
    {
        var year = await db.SchoolYears.AsNoTracking().SingleOrDefaultAsync(y => y.Id == schoolYearId);
        if (year is null)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = "School year not found." });
        }

        var sales = await db.VegetableSales.AsNoTracking()
            .Where(s => s.SchoolYearId == schoolYearId)
            .Select(s => new ReportBuilder.SaleInput(s.SaleDate, s.Amount))
            .ToListAsync();

        return Ok(ReportBuilder.BuildMonthlyIncome(year.Label, sales));
    }

    /// <summary>Kilos and pesos per vegetable, one line per vegetable and unit.</summary>
    [HttpGet("sales-by-vegetable")]
    public async Task<IActionResult> SalesByVegetable(long schoolYearId)
    {
        var year = await db.SchoolYears.AsNoTracking().SingleOrDefaultAsync(y => y.Id == schoolYearId);
        if (year is null)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = "School year not found." });
        }

        var sales = await db.VegetableSales.AsNoTracking()
            .Where(s => s.SchoolYearId == schoolYearId)
            .Select(s => new ReportBuilder.SaleByVegetableInput(
                s.Vegetable.Name, s.Unit.Name, s.Unit.Abbreviation, s.Quantity, s.Amount))
            .ToListAsync();

        return Ok(ReportBuilder.BuildSalesByVegetable(year.Label, sales));
    }

    /// <summary>Plantings grouped by status. Finished and failed are hidden unless include_closed=true.</summary>
    [HttpGet("planting-status")]
    public async Task<IActionResult> PlantingStatus(
        long schoolYearId,
        [FromQuery(Name = "include_closed")] bool includeClosed = false)
    {
        var year = await db.SchoolYears.AsNoTracking().SingleOrDefaultAsync(y => y.Id == schoolYearId);
        if (year is null)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = "School year not found." });
        }

        var plantings = await db.Plantings.AsNoTracking()
            .Where(p => p.SchoolYearId == schoolYearId)
            .Select(p => new ReportBuilder.PlantingInput(
                p.Id, p.Vegetable.Name, p.Location, p.PlantedOn, p.ExpectedHarvestOn, p.Status))
            .ToListAsync();

        var report = ReportBuilder.BuildPlantingStatus(
            year.Label, plantings, includeClosed, DateOnly.FromDateTime(DateTime.Today));

        return Ok(report);
    }

    private ReportSignatures Signatures()
    {
        return config.GetSection("Report").Get<ReportSignatures>() ?? new ReportSignatures();
    }
}
