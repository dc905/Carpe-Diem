using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CarpeDiem.Data.Migrations
{
    /// <inheritdoc />
    public partial class ModelUpdate20261208145920 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Group",
                table: "habits",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Step",
                table: "habits",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<string>(
                name: "Unit",
                table: "habits",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Group",
                table: "habits");

            migrationBuilder.DropColumn(
                name: "Step",
                table: "habits");

            migrationBuilder.DropColumn(
                name: "Unit",
                table: "habits");
        }
    }
}
