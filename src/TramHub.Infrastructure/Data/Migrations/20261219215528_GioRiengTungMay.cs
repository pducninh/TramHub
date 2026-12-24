using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class GioRiengTungMay : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "GiayBotTuyet",
                table: "CarWashSessions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "GiayHutBui",
                table: "CarWashSessions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "GiayXitNuoc",
                table: "CarWashSessions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "TheoTungMay",
                table: "CarWashSessions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "GiayBotTuyet",
                table: "CarWashPackages",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "GiayHutBui",
                table: "CarWashPackages",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "GiayXitNuoc",
                table: "CarWashPackages",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "TheoTungMay",
                table: "CarWashPackages",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GiayBotTuyet",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "GiayHutBui",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "GiayXitNuoc",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "TheoTungMay",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "GiayBotTuyet",
                table: "CarWashPackages");

            migrationBuilder.DropColumn(
                name: "GiayHutBui",
                table: "CarWashPackages");

            migrationBuilder.DropColumn(
                name: "GiayXitNuoc",
                table: "CarWashPackages");

            migrationBuilder.DropColumn(
                name: "TheoTungMay",
                table: "CarWashPackages");
        }
    }
}
