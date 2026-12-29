using KitaBackend.Models;
using Microsoft.EntityFrameworkCore;

namespace KitaBackend.Data;

/// <summary>Runs once if the tables are empty. The coordinator password defaults to
/// gpp123 for local convenience; set Seed:CoordinatorPassword (dotnet user-secrets) to override.</summary>
public static class DbSeeder
{
    private const string DefaultCoordinatorPassword = "gpp123";
    private static readonly (string Name, string Abbreviation)[] Units =
    [
        ("kilogram", "kg"),
        ("gram", "g"),
        ("piece", "pc"),
        ("bundle", "bundle"),
    ];

    private static readonly string[] Vegetables =
    [
        "Eggplant", "Okra", "Squash", "Sikwa", "Upo", "Sili (Spada)", "Sili (Atsal)",
        "Tomato", "Pepper", "Kangkong", "Bottle gourd", "Sponge gourd", "Bantijong",
        "Ampalaya", "String beans", "Pechay",
    ];

    public static async Task SeedAsync(AppDbContext db, IConfiguration config, ILogger logger)
    {
        if (!await db.Units.AnyAsync())
        {
            db.Units.AddRange(Units.Select(u => new Unit { Name = u.Name, Abbreviation = u.Abbreviation }));
            logger.LogInformation("Seeded {Count} units.", Units.Length);
        }

        if (!await db.Vegetables.AnyAsync())
        {
            db.Vegetables.AddRange(Vegetables.Select(v => new Vegetable { Name = v }));
            logger.LogInformation("Seeded {Count} vegetables.", Vegetables.Length);
        }

        if (!await db.SchoolYears.AnyAsync())
        {
            db.SchoolYears.Add(new SchoolYear
            {
                Label = "2026-2027",
                BeginningBalance = 22028.00m,
                IsActive = true,
            });
            logger.LogInformation("Seeded school year 2026-2027 with beginning balance 22028.00.");
        }

        if (!await db.Users.AnyAsync())
        {
            var email = config["Seed:CoordinatorEmail"]?.Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(email))
            {
                logger.LogWarning(
                    "Seed:CoordinatorEmail is not set; no coordinator account was created. Set it with: " +
                    "dotnet user-secrets set Seed:CoordinatorEmail <email> (or the Seed__CoordinatorEmail " +
                    "environment variable in deployment).");
            }
            else
            {
                var configured = config["Seed:CoordinatorPassword"];
                var password = string.IsNullOrWhiteSpace(configured)
                    ? DefaultCoordinatorPassword
                    : configured;
                if (string.IsNullOrWhiteSpace(configured))
                {
                    logger.LogWarning(
                        "Seed:CoordinatorPassword is not set; the coordinator account uses the default password. " +
                        "Set a private one with: dotnet user-secrets set Seed:CoordinatorPassword <password>");
                }
                db.Users.Add(new User
                {
                    Email = email,
                    PasswordHash = PasswordHasher.Hash(password),
                    Role = "coordinator",
                });
                logger.LogInformation("Seeded coordinator {Email}.", email);
            }
        }

        if (!await db.Signatures.AnyAsync())
        {
            // Carry the appsettings Report names into the Signatures tab so the
            // exports have blocks to print from the first run. Edit them there.
            var seeded = new List<Signature>();
            var report = config.GetSection("Report");

            var preparedName = report["PreparedBy:Name"]?.Trim();
            if (!string.IsNullOrWhiteSpace(preparedName))
            {
                seeded.Add(new Signature
                {
                    Name = preparedName!,
                    Position = report["PreparedBy:Title"]?.Trim() ?? "",
                    Label = "Prepared by",
                });
            }

            foreach (var approved in report.GetSection("ApprovedBy").GetChildren())
            {
                var name = approved["Name"]?.Trim();
                if (!string.IsNullOrWhiteSpace(name))
                {
                    seeded.Add(new Signature
                    {
                        Name = name!,
                        Position = approved["Title"]?.Trim() ?? "",
                        Label = "Approved by",
                    });
                }
            }

            if (seeded.Count > 0)
            {
                db.Signatures.AddRange(seeded);
                logger.LogInformation("Seeded {Count} report signatures from the Report config.", seeded.Count);
            }
        }

        await db.SaveChangesAsync(); // persist reference data so the school year has its real Id

        // The ledger itself: sales, other income, expenses, and plantings from the
        // coordinator's S.Y. 2026-27 records. Each part of LedgerSeeder runs only
        // when its table is empty, so real entries are never overwritten.
        var year = await db.SchoolYears.AsNoTracking().FirstOrDefaultAsync(y => y.IsActive)
            ?? await db.SchoolYears.AsNoTracking().OrderBy(y => y.Id).FirstOrDefaultAsync();
        if (year is not null)
        {
            await LedgerSeeder.SeedAsync(db, year.Id, logger);
        }
    }
}
