using System.Globalization;
using KitaBackend.Data;
using KitaBackend.Dtos;
using KitaBackend.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KitaBackend.Controllers;

/// <summary>GPP vegetable sales: the Word list. Amount is stored as typed, never computed from a price.</summary>
[ApiController]
[Route("api/vegetable-sales")]
public class VegetableSalesController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery(Name = "school_year_id")] long schoolYearId,
        [FromQuery(Name = "month")] string? month)
    {
        if (schoolYearId <= 0)
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["school_year_id"] = ["school_year_id is required."] })
            {
                Title = "Some values are invalid.",
            });
        }

        var year = await db.SchoolYears.AsNoTracking().SingleOrDefaultAsync(y => y.Id == schoolYearId);
        if (year is null)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = "School year not found." });
        }

        DateOnly? monthOf = null;
        if (!string.IsNullOrWhiteSpace(month))
        {
            if (!DateOnly.TryParseExact(month.Trim() + "-01", "yyyy-MM-dd",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            {
                return ValidationProblem(new ValidationProblemDetails(
                    new Dictionary<string, string[]> { ["month"] = ["month must be in YYYY-MM format."] })
                {
                    Title = "Some values are invalid.",
                });
            }
            monthOf = parsed;
        }

        var query = db.VegetableSales.AsNoTracking().Where(s => s.SchoolYearId == schoolYearId);
        if (monthOf is not null)
        {
            var m = monthOf.Value;
            query = query.Where(s => s.SaleDate.Year == m.Year && s.SaleDate.Month == m.Month);
        }

        var sales = await query
            .OrderByDescending(s => s.SaleDate)
            .ThenByDescending(s => s.Id)
            .ToListAsync();

        var vegetables = await db.Vegetables.ToDictionaryAsync(v => v.Id, v => v.Name);
        var units = await db.Units.ToDictionaryAsync(u => u.Id, u => u);

        var rows = sales.Select(s => new VegetableSaleDto(
            s.Id, s.SchoolYearId, s.SaleDate, s.VegetableId,
            vegetables.GetValueOrDefault(s.VegetableId, ""),
            s.Quantity, s.UnitId,
            units.GetValueOrDefault(s.UnitId)?.Name ?? "",
            units.GetValueOrDefault(s.UnitId)?.Abbreviation ?? "",
            s.Amount, s.Purchaser,
            DateWarnings.For(year.Label, s.SaleDate)));

        return Ok(rows);
    }

    [HttpPost]
    public async Task<IActionResult> Create(VegetableSaleRequest request)
    {
        var errors = await ValidateAsync(request);
        if (errors.Count > 0)
        {
            return ValidationProblem(new ValidationProblemDetails(errors) { Title = "Some values are invalid." });
        }

        var sale = new VegetableSale
        {
            SchoolYearId = request.SchoolYearId,
            SaleDate = request.SaleDate,
            VegetableId = request.VegetableId,
            Quantity = request.Quantity,
            UnitId = request.UnitId,
            Amount = request.Amount,
            Purchaser = request.Purchaser.Trim(),
        };
        db.VegetableSales.Add(sale);
        await db.SaveChangesAsync();

        return StatusCode(StatusCodes.Status201Created, await ToDtoAsync(sale));
    }

    [HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, VegetableSaleRequest request)
    {
        var sale = await db.VegetableSales.FindAsync(id);
        if (sale is null)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = "Sale not found." });
        }

        var errors = await ValidateAsync(request);
        if (errors.Count > 0)
        {
            return ValidationProblem(new ValidationProblemDetails(errors) { Title = "Some values are invalid." });
        }

        sale.SchoolYearId = request.SchoolYearId;
        sale.SaleDate = request.SaleDate;
        sale.VegetableId = request.VegetableId;
        sale.Quantity = request.Quantity;
        sale.UnitId = request.UnitId;
        sale.Amount = request.Amount;
        sale.Purchaser = request.Purchaser.Trim();
        await db.SaveChangesAsync();

        return Ok(await ToDtoAsync(sale));
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id)
    {
        var sale = await db.VegetableSales.FindAsync(id);
        if (sale is null)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = "Sale not found." });
        }

        db.VegetableSales.Remove(sale);
        await db.SaveChangesAsync();
        return NoContent();
    }

    private async Task<Dictionary<string, string[]>> ValidateAsync(VegetableSaleRequest request)
    {
        var errors = await ValidationHelpers.CheckReferencesAsync(
            db, request.SchoolYearId, request.VegetableId, request.UnitId);

        if (request.Quantity <= 0)
        {
            errors.With("quantity", "Quantity must be more than 0.");
        }

        if (!await db.Plantings.AnyAsync(p =>
            p.SchoolYearId == request.SchoolYearId
            && p.VegetableId == request.VegetableId
            && p.Status == Models.Planting.StatusHarvesting))
        {
            errors.With("vegetable_id", "Sales can only be recorded for vegetables with a planting in harvesting status.");
        }

        if (request.Amount < 0)
        {
            errors.With("amount", "Amount must be 0 or more.");
        }

        if (string.IsNullOrWhiteSpace(request.Purchaser))
        {
            errors.With("purchaser", "Purchaser is required.");
        }

        return errors;
    }

    private async Task<VegetableSaleDto> ToDtoAsync(VegetableSale sale)
    {
        var year = await db.SchoolYears.AsNoTracking().SingleAsync(y => y.Id == sale.SchoolYearId);
        var vegetable = await db.Vegetables.AsNoTracking().SingleAsync(v => v.Id == sale.VegetableId);
        var unit = await db.Units.AsNoTracking().SingleAsync(u => u.Id == sale.UnitId);

        return new VegetableSaleDto(
            sale.Id, sale.SchoolYearId, sale.SaleDate, sale.VegetableId, vegetable.Name,
            sale.Quantity, sale.UnitId, unit.Name, unit.Abbreviation,
            sale.Amount, sale.Purchaser,
            DateWarnings.For(year.Label, sale.SaleDate));
    }
}
