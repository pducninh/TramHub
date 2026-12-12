using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class LichSuMocChiaSeLoiNhuan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ChargingProfitSettings_TenantId",
                table: "ChargingProfitSettings");

            migrationBuilder.AddColumn<DateTime>(
                name: "ApDungTuNgay",
                table: "ChargingProfitSettings",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<string>(
                name: "GhiChu",
                table: "ChargingProfitSettings",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChargingProfitSettings_TenantId_ApDungTuNgay",
                table: "ChargingProfitSettings",
                columns: new[] { "TenantId", "ApDungTuNgay" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ChargingProfitSettings_TenantId_ApDungTuNgay",
                table: "ChargingProfitSettings");

            migrationBuilder.DropColumn(
                name: "ApDungTuNgay",
                table: "ChargingProfitSettings");

            migrationBuilder.DropColumn(
                name: "GhiChu",
                table: "ChargingProfitSettings");

            migrationBuilder.CreateIndex(
                name: "IX_ChargingProfitSettings_TenantId",
                table: "ChargingProfitSettings",
                column: "TenantId",
                unique: true);
        }
    }
}
