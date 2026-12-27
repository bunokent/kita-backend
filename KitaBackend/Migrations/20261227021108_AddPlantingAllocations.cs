using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace KitaBackend.Migrations
{
    /// <inheritdoc />
    public partial class AddPlantingAllocations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "planting_allocations",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    planting_id = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_planting_allocations", x => x.id);
                    table.CheckConstraint("ck_planting_allocations_status", "status IN ('planted','growing','harvesting','finished','failed')");
                    table.ForeignKey(
                        name: "fk_planting_allocations_plantings_planting_id",
                        column: x => x.planting_id,
                        principalTable: "plantings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_planting_allocations_planting_id_status",
                table: "planting_allocations",
                columns: new[] { "planting_id", "status" },
                unique: true);

            // Backfill: give every existing planting an allocation for its current
            // status so quantities can be moved from day one.
            migrationBuilder.Sql(@"
                INSERT INTO planting_allocations (planting_id, status, quantity, updated_at)
                SELECT id, status, quantity, now()
                FROM plantings
                WHERE quantity IS NOT NULL AND quantity > 0
                ON CONFLICT DO NOTHING;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "planting_allocations");
        }
    }
}
