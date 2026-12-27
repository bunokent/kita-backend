using KitaBackend.Models;
using Microsoft.EntityFrameworkCore;

namespace KitaBackend.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<SchoolYear> SchoolYears => Set<SchoolYear>();
    public DbSet<Unit> Units => Set<Unit>();
    public DbSet<Vegetable> Vegetables => Set<Vegetable>();
    public DbSet<User> Users => Set<User>();
    public DbSet<VegetableSale> VegetableSales => Set<VegetableSale>();
    public DbSet<OtherIncome> OtherIncomes => Set<OtherIncome>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<Planting> Plantings => Set<Planting>();
    public DbSet<PlantingStatusHistory> PlantingStatusHistories => Set<PlantingStatusHistory>();
    public DbSet<PlantingAllocation> PlantingAllocations => Set<PlantingAllocation>();
    public DbSet<Signature> Signatures => Set<Signature>();

    protected override void OnModelCreating(ModelBuilder mb)
    {
        mb.Entity<SchoolYear>(e =>
        {
            e.Property(x => x.Label).HasMaxLength(9).IsRequired();
            e.HasIndex(x => x.Label).IsUnique();
            e.Property(x => x.BeginningBalance).HasPrecision(12, 2);
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
            // Only one active year at a time.
            e.HasIndex(x => x.IsActive).IsUnique().HasFilter("is_active");
        });

        mb.Entity<Unit>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(50).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Abbreviation).HasMaxLength(10).IsRequired();
            e.HasIndex(x => x.Abbreviation).IsUnique();
        });

        mb.Entity<Vegetable>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        });

        mb.Entity<User>(e =>
        {
            e.Property(x => x.Email).HasMaxLength(255).IsRequired();
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.PasswordHash).HasMaxLength(255).IsRequired();
            e.Property(x => x.PasswordResetTokenHash).HasMaxLength(255);
            e.Property(x => x.TwoFactorTokenHash).HasMaxLength(255);
            e.Property(x => x.PasswordChangeTokenHash).HasMaxLength(255);
            e.Property(x => x.DisplayName).HasMaxLength(100);
            e.Property(x => x.Role).HasMaxLength(20).IsRequired();
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        });

        mb.Entity<VegetableSale>(e =>
        {
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_vegetable_sales_quantity", "quantity > 0");
                t.HasCheckConstraint("ck_vegetable_sales_amount", "amount >= 0");
            });
            e.Property(x => x.Quantity).HasPrecision(10, 2);
            e.Property(x => x.Amount).HasPrecision(12, 2);
            e.Property(x => x.Purchaser).HasMaxLength(150).IsRequired();
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
            e.HasIndex(x => new { x.SchoolYearId, x.SaleDate }).HasDatabaseName("ix_sales_year_date");
            e.HasOne<SchoolYear>().WithMany().HasForeignKey(x => x.SchoolYearId);
            e.HasOne(x => x.Vegetable).WithMany().HasForeignKey(x => x.VegetableId);
            e.HasOne(x => x.Unit).WithMany().HasForeignKey(x => x.UnitId);
        });

        mb.Entity<OtherIncome>(e =>
        {
            e.ToTable(t => t.HasCheckConstraint("ck_other_incomes_amount", "amount > 0"));
            e.Property(x => x.Particulars).HasMaxLength(255).IsRequired();
            e.Property(x => x.Amount).HasPrecision(12, 2);
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
            e.HasOne<SchoolYear>().WithMany().HasForeignKey(x => x.SchoolYearId);
        });

        mb.Entity<Expense>(e =>
        {
            e.ToTable(t => t.HasCheckConstraint("ck_expenses_amount", "amount > 0"));
            e.Property(x => x.Particulars).HasMaxLength(255).IsRequired();
            e.Property(x => x.Amount).HasPrecision(12, 2);
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
            e.HasOne<SchoolYear>().WithMany().HasForeignKey(x => x.SchoolYearId);
        });

        mb.Entity<Planting>(e =>
        {
            e.Property(x => x.Location).HasMaxLength(100);
            e.Property(x => x.Quantity).HasPrecision(10, 2);
            e.Property(x => x.Unit).HasMaxLength(10);
            e.Property(x => x.Status).HasMaxLength(20).IsRequired();
            e.ToTable(t => t.HasCheckConstraint(
                "ck_plantings_status",
                "status IN ('planted','growing','harvesting','finished','failed')"));
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
            e.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
            e.HasOne<SchoolYear>().WithMany().HasForeignKey(x => x.SchoolYearId);
            e.HasOne(x => x.Vegetable).WithMany().HasForeignKey(x => x.VegetableId);
        });

        mb.Entity<PlantingStatusHistory>(e =>
        {
            e.Property(x => x.Status).HasMaxLength(20).IsRequired();
            e.Property(x => x.Quantity).HasPrecision(10, 2);
            e.Property(x => x.Unit).HasMaxLength(10);
            e.Property(x => x.Notes).HasMaxLength(2000);
            e.Property(x => x.ChangedAt).HasDefaultValueSql("now()");
            e.HasOne(x => x.Planting).WithMany().HasForeignKey(x => x.PlantingId);
            e.HasIndex(x => new { x.PlantingId, x.ChangedAt });
        });

        mb.Entity<PlantingAllocation>(e =>
        {
            e.Property(x => x.Status).HasMaxLength(20).IsRequired();
            e.Property(x => x.Quantity).HasPrecision(10, 2);
            e.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
            e.ToTable(t => t.HasCheckConstraint(
                "ck_planting_allocations_status",
                "status IN ('planted','growing','harvesting','finished','failed')"));
            e.HasOne(x => x.Planting).WithMany().HasForeignKey(x => x.PlantingId);
            // One row per (planting, status): quantities merge when moved.
            e.HasIndex(x => new { x.PlantingId, x.Status }).IsUnique();
        });

        mb.Entity<Signature>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.Position).HasMaxLength(100).IsRequired();
            e.Property(x => x.Label).HasMaxLength(50).IsRequired();
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        });
    }
}
