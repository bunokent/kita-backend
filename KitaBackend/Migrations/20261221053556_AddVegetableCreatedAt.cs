using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KitaBackend.Migrations
{
    /// <inheritdoc />
    public partial class AddVegetableCreatedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "created_at",
                table: "vegetables",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "created_at",
                table: "vegetables");
        }
    }
}
