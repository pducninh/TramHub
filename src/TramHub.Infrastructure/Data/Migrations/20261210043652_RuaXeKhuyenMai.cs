using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RuaXeKhuyenMai : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PromotionId",
                table: "CarWashSessions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SoDiemGiam",
                table: "CarWashSessions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "SoTienGiam",
                table: "CarWashSessions",
                type: "decimal(18,0)",
                precision: 18,
                scale: 0,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "TenKhuyenMai",
                table: "CarWashSessions",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CarWashPromotions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    StationId = table.Column<int>(type: "int", nullable: true),
                    PackageId = table.Column<int>(type: "int", nullable: true),
                    Ten = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    MoTa = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Loai = table.Column<int>(type: "int", nullable: false),
                    KieuGiam = table.Column<int>(type: "int", nullable: false),
                    GiaTriGiam = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    GiamToiDaVnd = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: true),
                    SoLuotYeuCau = table.Column<int>(type: "int", nullable: false),
                    ChuKyTichLuot = table.Column<int>(type: "int", nullable: false),
                    TuGio = table.Column<TimeOnly>(type: "time", nullable: true),
                    DenGio = table.Column<TimeOnly>(type: "time", nullable: true),
                    SacToiThieuKwh = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: true),
                    SacTrongSoGio = table.Column<int>(type: "int", nullable: false),
                    TuNgay = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DenNgay = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UuTien = table.Column<int>(type: "int", nullable: false),
                    DangBat = table.Column<bool>(type: "bit", nullable: false),
                    NgayTao = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CarWashPromotions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CarWashPromotions_CarWashPackages_PackageId",
                        column: x => x.PackageId,
                        principalTable: "CarWashPackages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_CarWashPromotions_Stations_StationId",
                        column: x => x.StationId,
                        principalTable: "Stations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CarWashSessions_PromotionId",
                table: "CarWashSessions",
                column: "PromotionId");

            migrationBuilder.CreateIndex(
                name: "IX_CarWashSessions_TenantId_CustomerId_TrangThai_TaoLuc",
                table: "CarWashSessions",
                columns: new[] { "TenantId", "CustomerId", "TrangThai", "TaoLuc" });

            migrationBuilder.CreateIndex(
                name: "IX_CarWashPromotions_PackageId",
                table: "CarWashPromotions",
                column: "PackageId");

            migrationBuilder.CreateIndex(
                name: "IX_CarWashPromotions_StationId",
                table: "CarWashPromotions",
                column: "StationId");

            migrationBuilder.CreateIndex(
                name: "IX_CarWashPromotions_TenantId_DangBat_UuTien",
                table: "CarWashPromotions",
                columns: new[] { "TenantId", "DangBat", "UuTien" });

            migrationBuilder.AddForeignKey(
                name: "FK_CarWashSessions_CarWashPromotions_PromotionId",
                table: "CarWashSessions",
                column: "PromotionId",
                principalTable: "CarWashPromotions",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CarWashSessions_CarWashPromotions_PromotionId",
                table: "CarWashSessions");

            migrationBuilder.DropTable(
                name: "CarWashPromotions");

            migrationBuilder.DropIndex(
                name: "IX_CarWashSessions_PromotionId",
                table: "CarWashSessions");

            migrationBuilder.DropIndex(
                name: "IX_CarWashSessions_TenantId_CustomerId_TrangThai_TaoLuc",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "PromotionId",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "SoDiemGiam",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "SoTienGiam",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "TenKhuyenMai",
                table: "CarWashSessions");
        }
    }
}
