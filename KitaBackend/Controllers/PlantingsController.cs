using KitaBackend.Data;
using KitaBackend.Dtos;
using KitaBackend.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KitaBackend.Controllers;

[ApiController]
[Route("api/plantings")]
public class PlantingsController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery(Name = "school_year_id")] long schoolYearId,
        [FromQuery(Name = "status")] string? status)
    {
        if (schoolYearId <= 0)
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["school_year_id"] = ["school_year_id is required."] })
            {
                Title = "Some values are invalid.",
            });
        }

        if (!string.IsNullOrWhiteSpace(status) && !Planting.AllowedStatuses.Contains(status.Trim()))
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]>
                {
                    ["status"] = [$"Status must be one of: {string.Join(", ", Planting.AllowedStatuses)}."],
                })
            {
                Title = "Some values are invalid.",
            });
        }

        var query = db.Plantings.AsNoTracking().Where(p => p.SchoolYearId == schoolYearId);
        if (!string.IsNullOrWhiteSpace(status))
        {
            var wanted = status.Trim();
            query = query.Where(p => p.Status == wanted);
        }

        var plantings = await query
            .OrderBy(p => p.PlantedOn)
            .ThenBy(p => p.Id)
            .ToListAsync();

        var vegetables = await db.Vegetables.ToDictionaryAsync(v => v.Id, v => v.Name);
        var units = await db.Units.ToDictionaryAsync(u => u.Id, u => u.Name);

        var rows = plantings.Select(p => new PlantingDto(
            p.Id, p.SchoolYearId, p.VegetableId,
            vegetables.GetValueOrDefault(p.VegetableId, ""),
            p.PlantedOn, p.Location, p.Quantity, p.UnitId,
            p.UnitId is not null ? units.GetValueOrDefault(p.UnitId.Value) : null,
            p.ExpectedHarvestOn, p.Status, p.Notes, p.CreatedAt, p.UpdatedAt));

        return Ok(rows);
    }

    [HttpPost]
    public async Task<IActionResult> Create(PlantingRequest request)
    {
        var errors = await ValidateAsync(request, requireStatusValid: true);
        if (errors.Count > 0)
        {
            return ValidationProblem(new ValidationProblemDetails(errors) { Title = "Some values are invalid." });
        }

        var status = string.IsNullOrWhiteSpace(request.Status)
            ? Planting.StatusPlanted
            : request.Status.Trim();

        var planting = new Planting
        {
            SchoolYearId = request.SchoolYearId,
            VegetableId = request.VegetableId,
            PlantedOn = request.PlantedOn,
            Location = TrimOrNull(request.Location, 100),
            Quantity = request.Quantity,
            UnitId = request.UnitId,
            ExpectedHarvestOn = request.ExpectedHarvestOn,
            Status = status,
            Notes = TrimOrNull(request.Notes, int.MaxValue),
        };
        db.Plantings.Add(planting);
        await db.SaveChangesAsync();

        return StatusCode(StatusCodes.Status201Created, await ToDtoAsync(planting));
    }

    [HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, PlantingRequest request)
    {
        var planting = await db.Plantings.FindAsync(id);
        if (planting is null)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = "Planting not found." });
        }

        var errors = await ValidateAsync(request, requireStatusValid: true);
        if (errors.Count > 0)
        {
            return ValidationProblem(new ValidationProblemDetails(errors) { Title = "Some values are invalid." });
        }

        planting.SchoolYearId = request.SchoolYearId;
        planting.VegetableId = request.VegetableId;
        planting.PlantedOn = request.PlantedOn;
        planting.Location = TrimOrNull(request.Location, 100);
        planting.Quantity = request.Quantity;
        planting.UnitId = request.UnitId;
        planting.ExpectedHarvestOn = request.ExpectedHarvestOn;
        planting.Status = string.IsNullOrWhiteSpace(request.Status)
            ? planting.Status
            : request.Status.Trim();
        planting.Notes = TrimOrNull(request.Notes, int.MaxValue);
        planting.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();

        return Ok(await ToDtoAsync(planting));
    }

    /// <summary>The quick action from the list screen. Sets updated_at.</summary>
    [HttpPatch("{id:long}/status")]
    public async Task<IActionResult> PatchStatus(long id, PlantingStatusRequest request)
    {
        var planting = await db.Plantings.FindAsync(id);
        if (planting is null)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = "Planting not found." });
        }

        var status = request.Status?.Trim() ?? "";
        if (!Planting.AllowedStatuses.Contains(status))
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]>
                {
                    ["status"] = [$"Status must be one of: {string.Join(", ", Planting.AllowedStatuses)}."],
                })
            {
                Title = "Some values are invalid.",
            });
        }

        if (status == Planting.StatusFailed && string.IsNullOrWhiteSpace(request.Notes))
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]>
                {
                    ["notes"] = ["Notes are required when a planting is marked failed."],
                })
            {
                Title = "Some values are invalid.",
            });
        }

        planting.Status = status;
        if (!string.IsNullOrWhiteSpace(request.Notes))
        {
            planting.Notes = request.Notes.Trim();
        }
        planting.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();

        return Ok(await ToDtoAsync(planting));
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id)
    {
        var planting = await db.Plantings.FindAsync(id);
        if (planting is null)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = "Planting not found." });
        }

        db.Plantings.Remove(planting);
        await db.SaveChangesAsync();
        return NoContent();
    }

    private async Task<Dictionary<string, string[]>> ValidateAsync(PlantingRequest request, bool requireStatusValid)
    {
        var errors = await ValidationHelpers.CheckReferencesAsync(
            db, request.SchoolYearId, request.VegetableId, request.UnitId);

        if (request.Quantity is <= 0)
        {
            errors.With("quantity", "Quantity must be more than 0.");
        }

        if (requireStatusValid && !string.IsNullOrWhiteSpace(request.Status)
            && !Planting.AllowedStatuses.Contains(request.Status.Trim()))
        {
            errors.With("status", $"Status must be one of: {string.Join(", ", Planting.AllowedStatuses)}.");
        }

        if (requireStatusValid
            && request.Status?.Trim() == Planting.StatusFailed
            && string.IsNullOrWhiteSpace(request.Notes))
        {
            errors.With("notes", "Notes are required when a planting is marked failed.");
        }

        return errors;
    }

    private static string? TrimOrNull(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }
        var trimmed = value.Trim();
        return trimmed.Length > maxLength ? trimmed[..maxLength] : trimmed;
    }

    private async Task<PlantingDto> ToDtoAsync(Planting planting)
    {
        var vegetable = await db.Vegetables.AsNoTracking().SingleAsync(v => v.Id == planting.VegetableId);
        string? unitName = null;
        if (planting.UnitId is not null)
        {
            unitName = (await db.Units.AsNoTracking()
                .Where(u => u.Id == planting.UnitId.Value)
                .Select(u => u.Name)
                .SingleOrDefaultAsync());
        }

        return new PlantingDto(
            planting.Id, planting.SchoolYearId, planting.VegetableId, vegetable.Name,
            planting.PlantedOn, planting.Location, planting.Quantity, planting.UnitId, unitName,
            planting.ExpectedHarvestOn, planting.Status, planting.Notes,
            planting.CreatedAt, planting.UpdatedAt);
    }
}
