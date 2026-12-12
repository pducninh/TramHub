using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class NhuongQuyenVinDienMatTroi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "NguongCongSuatTruLonKw",
                table: "ChargingProfitSettings",
                type: "decimal(8,2)",
                precision: 8,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "TienChiaSeTruLon",
                table: "ChargingProfitSettings",
                type: "decimal(18,0)",
                precision: 18,
                scale: 0,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "TienChiaSeTruNho",
                table: "ChargingProfitSettings",
                type: "decimal(18,0)",
                precision: 18,
                scale: 0,
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "NguongCongSuatTruLonKw",
                table: "ChargingProfitSettings");

            migrationBuilder.DropColumn(
                name: "TienChiaSeTruLon",
                table: "ChargingProfitSettings");

            migrationBuilder.DropColumn(
                name: "TienChiaSeTruNho",
                table: "ChargingProfitSettings");
        }
    }
}
