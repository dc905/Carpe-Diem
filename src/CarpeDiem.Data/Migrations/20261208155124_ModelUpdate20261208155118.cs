using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CarpeDiem.Data.Migrations
{
    /// <inheritdoc />
    public partial class ModelUpdate20261208155118 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "EndDate",
                table: "habits",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "integration_keys",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "text", nullable: false),
                    Provider = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Secret = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_integration_keys", x => new { x.UserId, x.Provider });
                    table.ForeignKey(
                        name: "FK_integration_keys_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_habits_UserId_EndDate",
                table: "habits",
                columns: new[] { "UserId", "EndDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "integration_keys");

            migrationBuilder.DropIndex(
                name: "IX_habits_UserId_EndDate",
                table: "habits");

            migrationBuilder.DropColumn(
                name: "EndDate",
                table: "habits");
        }
    }
}
