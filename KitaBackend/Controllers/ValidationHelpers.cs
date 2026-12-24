using KitaBackend.Data;
using Microsoft.EntityFrameworkCore;

namespace KitaBackend.Controllers;

/// <summary>Small shared checks for the transaction controllers. No service layer: controllers
/// talk to AppDbContext directly, this only removes repeated reference checks.</summary>
internal static class ValidationHelpers
{
    public static async Task<Dictionary<string, string[]>> CheckReferencesAsync(
        AppDbContext db,
        long schoolYearId,
        long? vegetableId = null,
        long? unitId = null)
    {
        var errors = new Dictionary<string, string[]>();

        if (!await db.SchoolYears.AnyAsync(y => y.Id == schoolYearId))
        {
            errors["school_year_id"] = ["School year not found."];
        }

        if (vegetableId is not null && !await db.Vegetables.AnyAsync(v => v.Id == vegetableId))
        {
            errors["vegetable_id"] = ["Vegetable not found."];
        }

        if (unitId is not null && !await db.Units.AnyAsync(u => u.Id == unitId))
        {
            errors["unit_id"] = ["Unit not found."];
        }

        return errors;
    }

    public static Dictionary<string, string[]> With(this Dictionary<string, string[]> errors, string key, string message)
    {
        errors[key] = [message];
        return errors;
    }
}
