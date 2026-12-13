using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class TuPhucVu : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "DaThuongGioiThieu",
                table: "Tenants",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "GioiThieuBoiId",
                table: "Tenants",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "TuDangKy",
                table: "Tenants",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "MaGiamGia",
                table: "Invoices",
                type: "varchar(30)",
                unicode: false,
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "TienGiamMa",
                table: "Invoices",
                type: "decimal(14,0)",
                precision: 14,
                scale: 0,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "ChoPhepTuDangKy",
                table: "BillingSettings",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "NgayThuongGioiThieu",
                table: "BillingSettings",
                type: "int",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.CreateTable(
                name: "BankTransactions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Nguon = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    MaGiaoDich = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                    SoTien = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    NoiDung = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    SoTaiKhoan = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: true),
                    MaThamChieu = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: true),
                    ThoiGianGiaoDich = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NhanLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    MaHoaDon = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: true),
                    InvoiceId = table.Column<long>(type: "bigint", nullable: true),
                    TenantId = table.Column<int>(type: "int", nullable: true),
                    KetQua = table.Column<int>(type: "int", nullable: false),
                    GhiChu = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BankTransactions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Coupons",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Ma = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    MoTa = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    PhanTramGiam = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    SoTienGiam = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    HetHan = table.Column<DateTime>(type: "date", nullable: true),
                    SoLanToiDa = table.Column<int>(type: "int", nullable: true),
                    DaDung = table.Column<int>(type: "int", nullable: false),
                    ChiLanDau = table.Column<bool>(type: "bit", nullable: false),
                    DangBat = table.Column<bool>(type: "bit", nullable: false),
                    TaoLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NguoiTao = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Coupons", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EmailMessages",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: true),
                    Den = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    TieuDe = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    NoiDungHtml = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Loai = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    TaoLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    GuiLuc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ThuLaiSau = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SoLanThu = table.Column<int>(type: "int", nullable: false),
                    LoiCuoi = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmailMessages", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BankTransactions_MaGiaoDich",
                table: "BankTransactions",
                column: "MaGiaoDich",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BankTransactions_NhanLuc",
                table: "BankTransactions",
                column: "NhanLuc");

            migrationBuilder.CreateIndex(
                name: "IX_Coupons_Ma",
                table: "Coupons",
                column: "Ma",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmailMessages_GuiLuc_SoLanThu",
                table: "EmailMessages",
                columns: new[] { "GuiLuc", "SoLanThu" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BankTransactions");

            migrationBuilder.DropTable(
                name: "Coupons");

            migrationBuilder.DropTable(
                name: "EmailMessages");

            migrationBuilder.DropColumn(
                name: "DaThuongGioiThieu",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "GioiThieuBoiId",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "TuDangKy",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "MaGiamGia",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "TienGiamMa",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "ChoPhepTuDangKy",
                table: "BillingSettings");

            migrationBuilder.DropColumn(
                name: "NgayThuongGioiThieu",
                table: "BillingSettings");
        }
    }
}
