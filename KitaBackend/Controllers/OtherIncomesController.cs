using KitaBackend.Data;
using KitaBackend.Dtos;
using KitaBackend.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KitaBackend.Controllers;

/// <summary>Prize, bank interest, donation: the Excel INCOME column minus vegetable sales.</summary>
[ApiController]
[Route("api/other-incomes")]
public class OtherIncomesController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery(Name = "school_year_id")] long schoolYearId)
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

        var incomes = await db.OtherIncomes.AsNoTracking()
            .Where(i => i.SchoolYearId == schoolYearId)
            .OrderByDescending(i => i.IncomeDate)
            .ThenByDescending(i => i.Id)
            .ToListAsync();

        var rows = incomes.Select(i => new OtherIncomeDto(
            i.Id, i.SchoolYearId, i.IncomeDate, i.Particulars, i.Amount,
            DateWarnings.For(year.Label, i.IncomeDate)));

        return Ok(rows);
    }

    [HttpPost]
    public async Task<IActionResult> Create(OtherIncomeRequest request)
    {
        var errors = await ValidationHelpers.CheckReferencesAsync(db, request.SchoolYearId);

        if (request.Amount <= 0)
        {
            errors.With("amount", "Amount must be more than 0.");
        }

        if (string.IsNullOrWhiteSpace(request.Particulars))
        {
            errors.With("particulars", "Particulars is required.");
        }

        if (errors.Count > 0)
        {
            return ValidationProblem(new ValidationProblemDetails(errors) { Title = "Some values are invalid." });
        }

        var income = new OtherIncome
        {
            SchoolYearId = request.SchoolYearId,
            IncomeDate = request.IncomeDate,
            Particulars = request.Particulars.Trim(),
            Amount = request.Amount,
        };
        db.OtherIncomes.Add(income);
        await db.SaveChangesAsync();

        return StatusCode(StatusCodes.Status201Created, await ToDtoAsync(income));
    }

    [HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, OtherIncomeRequest request)
    {
        var income = await db.OtherIncomes.FindAsync(id);
        if (income is null)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = "Income entry not found." });
        }

        var errors = await ValidationHelpers.CheckReferencesAsync(db, request.SchoolYearId);

        if (request.Amount <= 0)
        {
            errors.With("amount", "Amount must be more than 0.");
        }

        if (string.IsNullOrWhiteSpace(request.Particulars))
        {
            errors.With("particulars", "Particulars is required.");
        }

        if (errors.Count > 0)
        {
            return ValidationProblem(new ValidationProblemDetails(errors) { Title = "Some values are invalid." });
        }

        income.SchoolYearId = request.SchoolYearId;
        income.IncomeDate = request.IncomeDate;
        income.Particulars = request.Particulars.Trim();
        income.Amount = request.Amount;
        await db.SaveChangesAsync();

        return Ok(await ToDtoAsync(income));
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id)
    {
        var income = await db.OtherIncomes.FindAsync(id);
        if (income is null)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = "Income entry not found." });
        }

        db.OtherIncomes.Remove(income);
        await db.SaveChangesAsync();
        return NoContent();
    }

    private async Task<OtherIncomeDto> ToDtoAsync(OtherIncome income)
    {
        var year = await db.SchoolYears.AsNoTracking().SingleAsync(y => y.Id == income.SchoolYearId);
        return new OtherIncomeDto(
            income.Id, income.SchoolYearId, income.IncomeDate, income.Particulars, income.Amount,
            DateWarnings.For(year.Label, income.IncomeDate));
    }
}
