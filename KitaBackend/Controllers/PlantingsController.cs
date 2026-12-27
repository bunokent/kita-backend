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
    /// <summary>Planting units: pieces (seedlings) or plots (area).</summary>
    private static readonly string[] AllowedUnits = ["pc", "plot"];

    /// <summary>Growth stages in progression order (failed is handled separately).</summary>
    private static readonly string[] ProgressionOrder =
        [Planting.StatusPlanted, Planting.StatusGrowing, Planting.StatusHarvesting, Planting.StatusFinished];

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

        // Load all allocations for these plantings in one query.
        var plantingIds = plantings.Select(p => p.Id).ToList();
        var allocations = await db.PlantingAllocations.AsNoTracking()
            .Where(a => plantingIds.Contains(a.PlantingId))
            .ToListAsync();
        var allocationsByPlanting = allocations
            .GroupBy(a => a.PlantingId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var rows = plantings.Select(p => new PlantingDto(
            p.Id, p.SchoolYearId, p.VegetableId,
            vegetables.GetValueOrDefault(p.VegetableId, ""),
            p.PlantedOn, p.Location, p.Quantity, p.Unit,
            p.ExpectedHarvestOn, p.Status, p.Notes, p.CreatedAt, p.UpdatedAt,
            (allocationsByPlanting.GetValueOrDefault(p.Id) ?? [])
                .Select(a => new PlantingAllocationDto(a.Status, a.Quantity))
                .ToList()));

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

        var unit = NormalizeUnit(request.Unit);

        var planting = new Planting
        {
            SchoolYearId = request.SchoolYearId,
            VegetableId = request.VegetableId,
            PlantedOn = request.PlantedOn,
            Location = TrimOrNull(request.Location, 100),
            Quantity = request.Quantity,
            Unit = unit,
            ExpectedHarvestOn = request.ExpectedHarvestOn,
            Status = status,
            Notes = TrimOrNull(request.Notes, int.MaxValue),
        };
        db.Plantings.Add(planting);
        await db.SaveChangesAsync();

        // Seed the initial allocation so quantities can be moved from day one.
        if (request.Quantity is > 0)
        {
            db.PlantingAllocations.Add(new PlantingAllocation
            {
                PlantingId = planting.Id,
                Status = status,
                Quantity = request.Quantity.Value,
                UpdatedAt = DateTimeOffset.UtcNow,
            });
            await db.SaveChangesAsync();
        }

        // Record initial status in history with the quantity at planting time.
        await AddStatusHistoryAsync(planting.Id, status, request.Quantity, unit, planting.Notes);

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

        var errors = await ValidateAsync(request, requireStatusValid: false);
        if (errors.Count > 0)
        {
            return ValidationProblem(new ValidationProblemDetails(errors) { Title = "Some values are invalid." });
        }

        var newUnit = NormalizeUnit(request.Unit);

        // Quantity is the total across allocations. Once a planting has been split
        // across several statuses, the quantity is owned by the move endpoint.
        var existingAllocations = await db.PlantingAllocations
            .Where(a => a.PlantingId == id)
            .ToListAsync();

        if (request.Quantity != planting.Quantity)
        {
            var distinctStatuses = existingAllocations.Select(a => a.Status).Distinct().Count();
            if (distinctStatuses > 1)
            {
                return ValidationProblem(new ValidationProblemDetails(
                    new Dictionary<string, string[]>
                    {
                        ["quantity"] = ["Quantity cannot be changed after a planting is split across statuses. " +
                            "Use the move action to adjust quantities per stage."],
                    })
                {
                    Title = "Some values are invalid.",
                });
            }

            planting.Quantity = request.Quantity;

            // Keep the single allocation in sync (or create it when missing).
            if (existingAllocations.Count == 1)
            {
                existingAllocations[0].Quantity = request.Quantity ?? 0;
                existingAllocations[0].UpdatedAt = DateTimeOffset.UtcNow;
                if (request.Quantity is <= 0)
                {
                    db.PlantingAllocations.Remove(existingAllocations[0]);
                }
            }
            else if (request.Quantity is > 0)
            {
                db.PlantingAllocations.Add(new PlantingAllocation
                {
                    PlantingId = id,
                    Status = planting.Status,
                    Quantity = request.Quantity.Value,
                    UpdatedAt = DateTimeOffset.UtcNow,
                });
            }
        }

        planting.SchoolYearId = request.SchoolYearId;
        planting.VegetableId = request.VegetableId;
        planting.PlantedOn = request.PlantedOn;
        planting.Location = TrimOrNull(request.Location, 100);
        planting.Unit = newUnit;
        planting.ExpectedHarvestOn = request.ExpectedHarvestOn;
        planting.Notes = TrimOrNull(request.Notes, int.MaxValue);
        planting.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();

        return Ok(await ToDtoAsync(planting));
    }

    /// <summary>
    /// Moves quantities between statuses. Example: a planting of 10 plots can move
    /// 5 to growing and 5 to failed in one call; the rest stays in the source.
    /// Targets must be valid forward transitions; failed targets require notes.
    /// </summary>
    [HttpPost("{id:long}/move")]
    public async Task<IActionResult> Move(long id, MoveQuantitiesRequest request)
    {
        var planting = await db.Plantings.FindAsync(id);
        if (planting is null)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = "Planting not found." });
        }

        var from = request.From?.Trim() ?? "";
        if (!Planting.AllowedStatuses.Contains(from))
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["from"] = ["A source status is required."] })
            {
                Title = "Some values are invalid.",
            });
        }

        // Terminal statuses cannot give anything away.
        if (!CanMoveFrom(from))
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["from"] = [$"'{from}' is a final status; nothing can be moved from it."] })
            {
                Title = "Some values are invalid.",
            });
        }

        if (request.Moves is null || request.Moves.Count == 0)
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["moves"] = ["At least one target status is required."] })
            {
                Title = "Some values are invalid.",
            });
        }

        var errors = new Dictionary<string, string[]>();

        // Validate each move target.
        var seenTargets = new HashSet<string>();
        decimal totalMoved = 0;
        foreach (var (item, index) in request.Moves.Select((m, i) => (m, i)))
        {
            var target = item.Status?.Trim() ?? "";
            if (!Planting.AllowedStatuses.Contains(target))
            {
                errors.With($"moves[{index}].status", $"Status must be one of: {string.Join(", ", Planting.AllowedStatuses)}.");
                continue;
            }

            if (!seenTargets.Add(target))
            {
                errors.With($"moves[{index}].status", $"Duplicate target status '{target}'.");
            }

            if (!IsValidStatusTransition(from, target))
            {
                errors.With($"moves[{index}].status",
                    $"Cannot move from '{from}' to '{target}'. Allowed next statuses: {DescribeAllowedTransitions(from)}.");
            }

            if (item.Quantity <= 0)
            {
                errors.With($"moves[{index}].quantity", "Quantity must be more than 0.");
            }

            totalMoved += item.Quantity > 0 ? item.Quantity : 0;
        }

        // Notes are required when anything is being marked failed.
        var targetingFailed = request.Moves.Any(m => m.Status?.Trim() == Planting.StatusFailed && m.Quantity > 0);
        if (targetingFailed && string.IsNullOrWhiteSpace(request.Notes))
        {
            errors.With("notes", "Notes are required when plants are moved to Failed.");
        }

        if (errors.Count > 0)
        {
            return ValidationProblem(new ValidationProblemDetails(errors) { Title = "Some values are invalid." });
        }

        // Load the source allocation.
        var allocations = await db.PlantingAllocations
            .Where(a => a.PlantingId == id)
            .ToListAsync();
        var source = allocations.SingleOrDefault(a => a.Status == from);
        if (source is null || source.Quantity <= 0)
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["from"] = [$"No plants are currently in '{from}' to move."] })
            {
                Title = "Some values are invalid.",
            });
        }

        if (totalMoved > source.Quantity)
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]>
                {
                    ["moves"] = [$"Cannot move {totalMoved} — only {source.Quantity} are in '{from}'."],
                })
            {
                Title = "Some values are invalid.",
            });
        }

        var now = DateTimeOffset.UtcNow;

        // Compute the post-move distribution first, then apply it. Moves only
        // redistribute quantity, so the planting total is unchanged.
        var postMove = allocations
            .GroupBy(a => a.Status)
            .ToDictionary(g => g.Key, g => g.Sum(a => a.Quantity));
        postMove[from] = Math.Max(0, postMove.GetValueOrDefault(from) - totalMoved);
        foreach (var item in request.Moves)
        {
            var target = item.Status.Trim();
            postMove[target] = postMove.GetValueOrDefault(target) + item.Quantity;
        }

        // Apply the distribution to the allocation rows.
        foreach (var (status, quantity) in postMove)
        {
            var row = allocations.SingleOrDefault(a => a.Status == status);
            if (quantity <= 0)
            {
                if (row is not null)
                {
                    db.PlantingAllocations.Remove(row);
                }
            }
            else if (row is not null)
            {
                row.Quantity = quantity;
                row.UpdatedAt = now;
            }
            else
            {
                db.PlantingAllocations.Add(new PlantingAllocation
                {
                    PlantingId = id,
                    Status = status,
                    Quantity = quantity,
                    UpdatedAt = now,
                });
            }
        }

        // Keep the summary status in sync: the furthest stage still holding plants.
        planting.Status = DeriveStatus(postMove);
        if (!string.IsNullOrWhiteSpace(request.Notes))
        {
            planting.Notes = request.Notes.Trim();
        }
        planting.UpdatedAt = now;
        await db.SaveChangesAsync();

        // Log every target as a history entry.
        var notesPrefix = $"Moved from {StatusLabel(from)}";
        foreach (var item in request.Moves)
        {
            var target = item.Status.Trim();
            var note = string.IsNullOrWhiteSpace(request.Notes)
                ? notesPrefix
                : $"{notesPrefix} — {request.Notes.Trim()}";
            await AddStatusHistoryAsync(id, target, item.Quantity, planting.Unit, note);
        }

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
            db, request.SchoolYearId, request.VegetableId);

        if (request.Quantity is <= 0)
        {
            errors.With("quantity", "Quantity must be more than 0.");
        }

        // Unit must be "pc" or "plot" when provided.
        if (!string.IsNullOrWhiteSpace(request.Unit) && !AllowedUnits.Contains(request.Unit.Trim()))
        {
            errors.With("unit", "Unit must be 'pc' (piece) or 'plot'.");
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

    /// <summary>Normalizes the unit to lowercase; returns null when empty.</summary>
    private static string? NormalizeUnit(string? unit)
    {
        return string.IsNullOrWhiteSpace(unit) ? null : unit.Trim().ToLowerInvariant();
    }

    /// <summary>Only growing stages can give quantity away; finished and failed are final.</summary>
    private static bool CanMoveFrom(string status)
    {
        return status is Planting.StatusPlanted or Planting.StatusGrowing or Planting.StatusHarvesting;
    }

    /// <summary>
    /// Validates status transitions. A planting moves forward through the growth
    /// stages and can be marked failed at any point; it never moves backwards.
    /// planted → growing → harvesting → finished (terminal); failed is terminal.
    /// </summary>
    private static bool IsValidStatusTransition(string from, string to)
    {
        if (from == to)
        {
            return true;
        }

        return from switch
        {
            Planting.StatusPlanted => to is Planting.StatusGrowing or Planting.StatusFailed,
            Planting.StatusGrowing => to is Planting.StatusHarvesting or Planting.StatusFailed,
            Planting.StatusHarvesting => to is Planting.StatusFinished or Planting.StatusFailed,
            _ => false, // finished and failed are terminal
        };
    }

    /// <summary>Human-readable list of allowed next statuses, used in validation messages.</summary>
    private static string DescribeAllowedTransitions(string from)
    {
        return from switch
        {
            Planting.StatusPlanted => "growing, failed",
            Planting.StatusGrowing => "harvesting, failed",
            Planting.StatusHarvesting => "finished, failed",
            _ => "none (this status is final)",
        };
    }

    /// <summary>
    /// Derives the planting's summary status from a post-move quantity map:
    /// the furthest growth stage that still holds plants, or failed when
    /// nothing else remains.
    /// </summary>
    private static string DeriveStatus(Dictionary<string, decimal> quantities)
    {
        for (var i = ProgressionOrder.Length - 1; i >= 0; i--)
        {
            if (quantities.GetValueOrDefault(ProgressionOrder[i]) > 0)
            {
                return ProgressionOrder[i];
            }
        }
        return Planting.StatusFailed;
    }

    private static string StatusLabel(string status)
    {
        return status switch
        {
            Planting.StatusPlanted => "Planted",
            Planting.StatusGrowing => "Growing",
            Planting.StatusHarvesting => "Harvesting",
            Planting.StatusFinished => "Finished",
            Planting.StatusFailed => "Failed",
            _ => status,
        };
    }

    private async Task<PlantingDto> ToDtoAsync(Planting planting)
    {
        var vegetable = await db.Vegetables.AsNoTracking().SingleAsync(v => v.Id == planting.VegetableId);
        var allocations = await db.PlantingAllocations.AsNoTracking()
            .Where(a => a.PlantingId == planting.Id)
            .ToListAsync();

        return new PlantingDto(
            planting.Id, planting.SchoolYearId, planting.VegetableId, vegetable.Name,
            planting.PlantedOn, planting.Location, planting.Quantity, planting.Unit,
            planting.ExpectedHarvestOn, planting.Status, planting.Notes,
            planting.CreatedAt, planting.UpdatedAt,
            allocations.Select(a => new PlantingAllocationDto(a.Status, a.Quantity)).ToList());
    }

    /// <summary>Records a status change in the planting's history with the quantity at that stage.</summary>
    private async Task AddStatusHistoryAsync(
        long plantingId, string status, decimal? quantity, string? unit, string? notes)
    {
        var history = new PlantingStatusHistory
        {
            PlantingId = plantingId,
            Status = status,
            Quantity = quantity,
            Unit = unit,
            Notes = notes,
            ChangedAt = DateTimeOffset.UtcNow,
        };
        db.PlantingStatusHistories.Add(history);
        await db.SaveChangesAsync();
    }

    /// <summary>Detailed view of a planting with its allocations, status history and sales.</summary>
    [HttpGet("{id:long}/detail")]
    public async Task<IActionResult> Detail(long id)
    {
        var planting = await db.Plantings.AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == id);
        if (planting is null)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = "Planting not found." });
        }

        var vegetable = await db.Vegetables.AsNoTracking()
            .Where(v => v.Id == planting.VegetableId)
            .Select(v => v.Name)
            .SingleAsync();

        var allocations = await db.PlantingAllocations.AsNoTracking()
            .Where(a => a.PlantingId == id)
            .ToListAsync();

        // Get status history with quantity at each stage.
        var history = await db.PlantingStatusHistories.AsNoTracking()
            .Where(h => h.PlantingId == id)
            .OrderBy(h => h.ChangedAt)
            .Select(h => new PlantingStatusHistoryDto(h.Id, h.Status, h.Quantity, h.Unit, h.Notes, h.ChangedAt))
            .ToListAsync();

        // Get sales associated with this planting's vegetable in the same school year.
        // Note: Sales are linked by vegetable_id and school_year_id, not directly to planting_id.
        var sales = await db.VegetableSales.AsNoTracking()
            .Where(s => s.SchoolYearId == planting.SchoolYearId && s.VegetableId == planting.VegetableId)
            .OrderByDescending(s => s.SaleDate)
            .Select(s => new PlantingSaleDto(
                s.Id,
                s.SaleDate,
                s.Quantity,
                s.Unit.Abbreviation,
                s.Amount,
                s.Purchaser))
            .ToListAsync();

        var totalQuantity = sales.Sum(s => s.Quantity);
        var totalAmount = sales.Sum(s => s.Amount);

        return Ok(new PlantingDetailDto(
            planting.Id,
            planting.SchoolYearId,
            planting.VegetableId,
            vegetable,
            planting.PlantedOn,
            planting.Location,
            planting.Quantity,
            planting.Unit,
            planting.ExpectedHarvestOn,
            planting.Status,
            planting.Notes,
            planting.CreatedAt,
            planting.UpdatedAt,
            allocations.Select(a => new PlantingAllocationDto(a.Status, a.Quantity)).ToList(),
            history,
            sales,
            totalQuantity,
            totalAmount));
    }
}