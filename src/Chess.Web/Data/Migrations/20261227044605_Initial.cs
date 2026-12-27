using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Chess.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Games",
                columns: table => new
                {
                    Id = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    Moves = table.Column<string>(type: "TEXT", nullable: false),
                    WhiteTokenHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    BlackTokenHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    ComputerColor = table.Column<string>(type: "TEXT", maxLength: 8, nullable: true),
                    Level = table.Column<string>(type: "TEXT", maxLength: 8, nullable: true),
                    ResignedBy = table.Column<string>(type: "TEXT", maxLength: 8, nullable: true),
                    IsOver = table.Column<bool>(type: "INTEGER", nullable: false),
                    Version = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Games", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Games_IsOver_ComputerColor",
                table: "Games",
                columns: new[] { "IsOver", "ComputerColor" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Games");
        }
    }
}
