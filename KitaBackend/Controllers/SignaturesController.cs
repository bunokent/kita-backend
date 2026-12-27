using KitaBackend.Data;
using KitaBackend.Dtos;
using KitaBackend.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KitaBackend.Controllers;

/// <summary>The Signatures tab: the names printed under the report exports, each
/// with its position and the label above the line ("Prepared by" / "Approved by").
/// Global list, not per school year.</summary>
[ApiController]
[Route("api/signatures")]
public class SignaturesController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List()
    {
        var signatures = await db.Signatures.AsNoTracking()
            .OrderBy(s => s.Id)
            .ToListAsync();

        return Ok(signatures.Select(ToDto));
    }

    [HttpPost]
    public async Task<IActionResult> Create(CreateSignatureRequest request)
    {
        var errors = Validate(request.Name, request.Position, request.Label);
        if (errors.Count > 0)
        {
            return ValidationProblem(new ValidationProblemDetails(errors) { Title = "Some values are invalid." });
        }

        var signature = new Signature
        {
            Name = request.Name.Trim(),
            Position = request.Position.Trim(),
            Label = request.Label.Trim(),
        };
        db.Signatures.Add(signature);
        await db.SaveChangesAsync();

        return StatusCode(StatusCodes.Status201Created, ToDto(signature));
    }

    [HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, UpdateSignatureRequest request)
    {
        var signature = await db.Signatures.FindAsync(id);
        if (signature is null)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = "Signature not found." });
        }

        var errors = Validate(request.Name, request.Position, request.Label);
        if (errors.Count > 0)
        {
            return ValidationProblem(new ValidationProblemDetails(errors) { Title = "Some values are invalid." });
        }

        signature.Name = request.Name.Trim();
        signature.Position = request.Position.Trim();
        signature.Label = request.Label.Trim();
        await db.SaveChangesAsync();

        return Ok(ToDto(signature));
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id)
    {
        var signature = await db.Signatures.FindAsync(id);
        if (signature is null)
        {
            return NotFound(new ProblemDetails { Status = 404, Title = "Signature not found." });
        }

        db.Signatures.Remove(signature);
        await db.SaveChangesAsync();
        return NoContent();
    }

    private static Dictionary<string, string[]> Validate(string? name, string? position, string? label)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(name))
        {
            errors.With("name", "Name is required.");
        }
        else if (name.Trim().Length > 100)
        {
            errors.With("name", "Name must be 100 characters or less.");
        }

        if (string.IsNullOrWhiteSpace(position))
        {
            errors.With("position", "Position is required.");
        }
        else if (position.Trim().Length > 100)
        {
            errors.With("position", "Position must be 100 characters or less.");
        }

        if (string.IsNullOrWhiteSpace(label))
        {
            errors.With("label", "Label is required.");
        }
        else if (label.Trim().Length > 50)
        {
            errors.With("label", "Label must be 50 characters or less.");
        }

        return errors;
    }

    private static SignatureDto ToDto(Signature signature) =>
        new(signature.Id, signature.Name, signature.Position, signature.Label);
}