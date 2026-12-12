using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RuaXeChiPhiLoiNhuan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "DonGiaDienVnd",
                table: "CarWashSettings",
                type: "decimal(18,0)",
                precision: 18,
                scale: 0,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ChiPhiDienVnd",
                table: "CarWashSessions",
                type: "decimal(18,0)",
                precision: 18,
                scale: 0,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ChiPhiVatTuVnd",
                table: "CarWashSessions",
                type: "decimal(18,0)",
                precision: 18,
                scale: 0,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "DienDuKienKwh",
                table: "CarWashSessions",
                type: "decimal(8,3)",
                precision: 8,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "DonGiaDienVnd",
                table: "CarWashSessions",
                type: "decimal(18,0)",
                precision: 18,
                scale: 0,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ChiPhiVatTuVnd",
                table: "CarWashPackages",
                type: "decimal(18,0)",
                precision: 18,
                scale: 0,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "DienDuKienKwh",
                table: "CarWashPackages",
                type: "decimal(8,3)",
                precision: 8,
                scale: 3,
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DonGiaDienVnd",
                table: "CarWashSettings");

            migrationBuilder.DropColumn(
                name: "ChiPhiDienVnd",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "ChiPhiVatTuVnd",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "DienDuKienKwh",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "DonGiaDienVnd",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "ChiPhiVatTuVnd",
                table: "CarWashPackages");

            migrationBuilder.DropColumn(
                name: "DienDuKienKwh",
                table: "CarWashPackages");
        }
    }
}
