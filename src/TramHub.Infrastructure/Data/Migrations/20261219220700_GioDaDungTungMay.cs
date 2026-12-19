using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class GioDaDungTungMay : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DaDungBotTuyet",
                table: "CarWashSessions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "DaDungHutBui",
                table: "CarWashSessions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "DaDungXitNuoc",
                table: "CarWashSessions",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DaDungBotTuyet",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "DaDungHutBui",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "DaDungXitNuoc",
                table: "CarWashSessions");
        }
    }
}
