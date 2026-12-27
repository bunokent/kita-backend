using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KitaBackend.Migrations
{
    /// <inheritdoc />
    public partial class PlantingQuantityPerStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_plantings_units_unit_id",
                table: "plantings");

            migrationBuilder.DropIndex(
                name: "ix_plantings_unit_id",
                table: "plantings");

            migrationBuilder.DropColumn(
                name: "unit_id",
                table: "plantings");

            migrationBuilder.AddColumn<string>(
                name: "unit",
                table: "plantings",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "quantity",
                table: "planting_status_histories",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "unit",
                table: "planting_status_histories",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "unit",
                table: "plantings");

            migrationBuilder.DropColumn(
                name: "quantity",
                table: "planting_status_histories");

            migrationBuilder.DropColumn(
                name: "unit",
                table: "planting_status_histories");

            migrationBuilder.AddColumn<long>(
                name: "unit_id",
                table: "plantings",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_plantings_unit_id",
                table: "plantings",
                column: "unit_id");

            migrationBuilder.AddForeignKey(
                name: "fk_plantings_units_unit_id",
                table: "plantings",
                column: "unit_id",
                principalTable: "units",
                principalColumn: "id");
        }
    }
}
