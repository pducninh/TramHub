using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ChotCaTienMat : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "ChotCaId",
                table: "PosOrders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NguoiThuId",
                table: "PosOrders",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TaoTaiTenantId",
                table: "Customers",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ChotCaId",
                table: "CarWashSessions",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GhiChu",
                table: "CarWashSessions",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NguoiThuId",
                table: "CarWashSessions",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CashHandovers",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    HoTen = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    TuLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DenLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SoKhoan = table.Column<int>(type: "int", nullable: false),
                    TienHeThong = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    TienDungGiuaChung = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    TienNop = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    TienNhan = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: true),
                    GhiChu = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    GhiChuNhan = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    TrangThai = table.Column<int>(type: "int", nullable: false),
                    TaoLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NhanLuc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NguoiNhan = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CashHandovers", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PosOrders_TenantId_NguoiThuId_ChotCaId",
                table: "PosOrders",
                columns: new[] { "TenantId", "NguoiThuId", "ChotCaId" });

            migrationBuilder.CreateIndex(
                name: "IX_CarWashSessions_TenantId_NguoiThuId_ChotCaId",
                table: "CarWashSessions",
                columns: new[] { "TenantId", "NguoiThuId", "ChotCaId" });

            migrationBuilder.CreateIndex(
                name: "IX_CashHandovers_TenantId_TrangThai_TaoLuc",
                table: "CashHandovers",
                columns: new[] { "TenantId", "TrangThai", "TaoLuc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CashHandovers");

            migrationBuilder.DropIndex(
                name: "IX_PosOrders_TenantId_NguoiThuId_ChotCaId",
                table: "PosOrders");

            migrationBuilder.DropIndex(
                name: "IX_CarWashSessions_TenantId_NguoiThuId_ChotCaId",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "ChotCaId",
                table: "PosOrders");

            migrationBuilder.DropColumn(
                name: "NguoiThuId",
                table: "PosOrders");

            migrationBuilder.DropColumn(
                name: "TaoTaiTenantId",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "ChotCaId",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "GhiChu",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "NguoiThuId",
                table: "CarWashSessions");
        }
    }
}
