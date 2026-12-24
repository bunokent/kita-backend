using KitaBackend.Data;
using KitaBackend.Dtos;
using KitaBackend.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KitaBackend.Controllers;

/// <summary>The Excel EXPENSES column.</summary>
[ApiController]
[Route("api/expenses")]
public class ExpensesController(AppDbContext db) : ControllerBase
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

        var expenses = await db.Expenses.AsNoTracking()
            .Where(e => e.SchoolYearId == schoolYearId)
            .OrderByDescending(e => e.ExpenseDate)
            .ThenByDescending(e => e.Id)
            .ToListAsync();

        var rows = expenses.Select(e => new ExpenseDto(
            e.Id, e.SchoolYearId, e.ExpenseDate, e.Particulars, e.Amount,
            DateWarnings.For(year.Label, e.ExpenseDate)));

        return Ok(rows);
    }

    [HttpPost]
    public async Task<IActionResult> Create(ExpenseRequest request)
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

        var expense = new Expense
        {
            SchoolYearId = request.SchoolYearId,
            ExpenseDate = request.ExpenseDate,
            Particulars = request.Particulars.Trim(),
            Amount = request.Amount,
        };
        db.Expenses.Add(expense);
        await db.SaveChangesAsync();

        return StatusCode(StatusCodes.Status201Created, await ToDtoAsync(expense));
    }

    [HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, ExpenseRequest request)
    {
        var expense = await db.Expenses.FindAsync(id);
        if (expense is null)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = "Expense not found." });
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

        expense.SchoolYearId = request.SchoolYearId;
        expense.ExpenseDate = request.ExpenseDate;
        expense.Particulars = request.Particulars.Trim();
        expense.Amount = request.Amount;
        await db.SaveChangesAsync();

        return Ok(await ToDtoAsync(expense));
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id)
    {
        var expense = await db.Expenses.FindAsync(id);
        if (expense is null)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = "Expense not found." });
        }

        db.Expenses.Remove(expense);
        await db.SaveChangesAsync();
        return NoContent();
    }

    private async Task<ExpenseDto> ToDtoAsync(Expense expense)
    {
        var year = await db.SchoolYears.AsNoTracking().SingleAsync(y => y.Id == expense.SchoolYearId);
        return new ExpenseDto(
            expense.Id, expense.SchoolYearId, expense.ExpenseDate, expense.Particulars, expense.Amount,
            DateWarnings.For(year.Label, expense.ExpenseDate));
    }
}
