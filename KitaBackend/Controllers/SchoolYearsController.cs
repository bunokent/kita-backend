using System.Text.RegularExpressions;
using KitaBackend.Data;
using KitaBackend.Dtos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KitaBackend.Controllers;

[ApiController]
[Route("api/school-years")]
public partial class SchoolYearsController(AppDbContext db) : ControllerBase
{
    [GeneratedRegex(@"^\d{4}-\d{4}$")]
    private static partial Regex LabelPattern();

    [HttpGet]
    public async Task<IActionResult> List()
    {
        var years = await db.SchoolYears
            .AsNoTracking()
            .OrderByDescending(y => y.Label)
            .Select(y => new SchoolYearDto(y.Id, y.Label, y.BeginningBalance, y.IsActive, y.CreatedAt))
            .ToListAsync();
        return Ok(years);
    }

    [HttpPost]
    public async Task<IActionResult> Create(CreateSchoolYearRequest request)
    {
        var label = request.Label?.Trim() ?? "";
        if (!LabelPattern().IsMatch(label))
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["label"] = ["Use a label like 2027-2028."] })
            {
                Title = "Some values are invalid.",
            });
        }

        if (await db.SchoolYears.AnyAsync(y => y.Label == label))
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = $"School year {label} already exists.",
            });
        }

        var year = new Models.SchoolYear
        {
            Label = label,
            BeginningBalance = request.BeginningBalance,
            IsActive = false,
        };
        db.SchoolYears.Add(year);
        await db.SaveChangesAsync();

        return StatusCode(StatusCodes.Status201Created,
            new SchoolYearDto(year.Id, year.Label, year.BeginningBalance, year.IsActive, year.CreatedAt));
    }

    [HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, UpdateSchoolYearRequest request)
    {
        var year = await db.SchoolYears.FindAsync(id);
        if (year is null)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = "School year not found." });
        }

        year.BeginningBalance = request.BeginningBalance;
        await db.SaveChangesAsync();

        return Ok(new SchoolYearDto(year.Id, year.Label, year.BeginningBalance, year.IsActive, year.CreatedAt));
    }

    /// <summary>Sets this one active and all others inactive in one transaction.</summary>
    [HttpPost("{id:long}/activate")]
    public async Task<IActionResult> Activate(long id)
    {
        var year = await db.SchoolYears.FindAsync(id);
        if (year is null)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = "School year not found." });
        }

        var others = await db.SchoolYears.Where(y => y.IsActive && y.Id != id).ToListAsync();
        foreach (var other in others)
        {
            other.IsActive = false;
        }

        year.IsActive = true;
        await db.SaveChangesAsync();

        return Ok(new SchoolYearDto(year.Id, year.Label, year.BeginningBalance, year.IsActive, year.CreatedAt));
    }
}
