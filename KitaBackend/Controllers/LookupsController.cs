using KitaBackend.Data;
using KitaBackend.Dtos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KitaBackend.Controllers;

/// <summary>Vegetables and units: the reference data for the forms.</summary>
[ApiController]
[Route("api")]
public class LookupsController(AppDbContext db) : ControllerBase
{
    [HttpGet("vegetables")]
    public async Task<IActionResult> Vegetables()
    {
        var vegetables = await db.Vegetables
            .AsNoTracking()
            .OrderBy(v => v.Name)
            .Select(v => new VegetableDto(
                v.Id,
                v.Name,
                db.Plantings.Count(p => p.VegetableId == v.Id),
                db.VegetableSales.Count(s => s.VegetableId == v.Id),
                v.CreatedAt))
            .ToListAsync();
        return Ok(vegetables);
    }

    [HttpPost("vegetables")]
    public async Task<IActionResult> CreateVegetable(CreateVegetableRequest request)
    {
        var name = request.Name?.Trim() ?? "";
        if (name.Length == 0)
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["name"] = ["Name is required."] })
            {
                Title = "Some values are invalid.",
            });
        }

        if (name.Length > 100)
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["name"] = ["Name must be 100 characters or less."] })
            {
                Title = "Some values are invalid.",
            });
        }

        var exists = await db.Vegetables.AnyAsync(v => v.Name.ToLower() == name.ToLower());
        if (exists)
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = $"A vegetable named {name} already exists.",
            });
        }

        var vegetable = new Models.Vegetable { Name = name };
        db.Vegetables.Add(vegetable);
        await db.SaveChangesAsync();

        return StatusCode(StatusCodes.Status201Created,
            new VegetableDto(vegetable.Id, vegetable.Name, 0, 0, vegetable.CreatedAt));
    }

    [HttpPut("vegetables/{id:long}")]
    public async Task<IActionResult> UpdateVegetable(long id, UpdateVegetableRequest request)
    {
        var vegetable = await db.Vegetables.SingleOrDefaultAsync(v => v.Id == id);
        if (vegetable is null)
        {
            return NotFound();
        }

        var name = request.Name?.Trim() ?? "";
        if (name.Length == 0)
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["name"] = ["Name is required."] })
            {
                Title = "Some values are invalid.",
            });
        }

        if (name.Length > 100)
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["name"] = ["Name must be 100 characters or less."] })
            {
                Title = "Some values are invalid.",
            });
        }

        if (await db.Vegetables.AnyAsync(v => v.Id != id && v.Name.ToLower() == name.ToLower()))
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = $"A vegetable named {name} already exists.",
            });
        }

        vegetable.Name = name;
        await db.SaveChangesAsync();

        var plantingCount = await db.Plantings.CountAsync(p => p.VegetableId == id);
        var salesCount = await db.VegetableSales.CountAsync(s => s.VegetableId == id);
        return Ok(new VegetableDto(vegetable.Id, vegetable.Name, plantingCount, salesCount, vegetable.CreatedAt));
    }

    /// <summary>Removes an unused vegetable. Vegetables that already appear in sales or
    /// plantings are protected: deleting them would erase or cascade ledger history.</summary>
    [HttpDelete("vegetables/{id:long}")]
    public async Task<IActionResult> DeleteVegetable(long id)
    {
        var vegetable = await db.Vegetables.SingleOrDefaultAsync(v => v.Id == id);
        if (vegetable is null)
        {
            return NotFound();
        }

        var sales = await db.VegetableSales.AnyAsync(s => s.VegetableId == id);
        var plantings = await db.Plantings.AnyAsync(p => p.VegetableId == id);
        if (sales || plantings)
        {
            var reason = sales && plantings
                ? "It is used in sales and plantings."
                : sales
                    ? "It is used in sales."
                    : "It is used in plantings.";
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = $"{vegetable.Name} cannot be deleted. {reason}",
            });
        }

        db.Vegetables.Remove(vegetable);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet("units")]
    public async Task<IActionResult> Units()
    {
        var units = await db.Units
            .AsNoTracking()
            .OrderBy(u => u.Id)
            .Select(u => new UnitDto(u.Id, u.Name, u.Abbreviation))
            .ToListAsync();
        return Ok(units);
    }
}
