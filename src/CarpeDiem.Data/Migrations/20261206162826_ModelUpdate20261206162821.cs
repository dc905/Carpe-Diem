using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CarpeDiem.Data.Migrations
{
    /// <inheritdoc />
    public partial class ModelUpdate20261206162821 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Skipped",
                table: "habit_entries",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Skipped",
                table: "habit_entries");
        }
    }
}
