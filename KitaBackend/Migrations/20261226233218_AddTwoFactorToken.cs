using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KitaBackend.Migrations
{
    /// <inheritdoc />
    public partial class AddTwoFactorToken : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "two_factor_token_expires_at",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "two_factor_token_hash",
                table: "users",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "two_factor_token_expires_at",
                table: "users");

            migrationBuilder.DropColumn(
                name: "two_factor_token_hash",
                table: "users");
        }
    }
}
