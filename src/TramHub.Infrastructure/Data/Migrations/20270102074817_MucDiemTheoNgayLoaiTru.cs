using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class MucDiemTheoNgayLoaiTru : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CongSuatKw",
                table: "PointRateRules",
                type: "decimal(6,1)",
                precision: 6,
                scale: 1,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DenNgay",
                table: "PointRateRules",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "TuNgay",
                table: "PointRateRules",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CongSuatKw",
                table: "PointRateRules");

            migrationBuilder.DropColumn(
                name: "DenNgay",
                table: "PointRateRules");

            migrationBuilder.DropColumn(
                name: "TuNgay",
                table: "PointRateRules");
        }
    }
}
