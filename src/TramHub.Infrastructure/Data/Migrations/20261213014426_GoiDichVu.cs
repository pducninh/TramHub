using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class GoiDichVu : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "DaGiaHanDungThu",
                table: "Tenants",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "HetHan",
                table: "Tenants",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HoaDonDiaChi",
                table: "Tenants",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HoaDonEmail",
                table: "Tenants",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HoaDonMaSoThue",
                table: "Tenants",
                type: "varchar(20)",
                unicode: false,
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HoaDonTenDonVi",
                table: "Tenants",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "LaDungThu",
                table: "Tenants",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "PlanId",
                table: "Tenants",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SoTramDangKy",
                table: "Tenants",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "BillingSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    NganHangBin = table.Column<string>(type: "varchar(6)", unicode: false, maxLength: 6, nullable: true),
                    SoTaiKhoan = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: true),
                    TenTaiKhoan = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ThueSuatPhanTram = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    KyThanhToan = table.Column<string>(type: "varchar(200)", unicode: false, maxLength: 200, nullable: false),
                    GiaRuaXeKhoangThang = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    GiaPosTramThang = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    TienThieuChoPhep = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    GhiChuThanhToan = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CapNhatLuc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BillingSettings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Plans",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Ma = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    Ten = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    MoTa = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    GiaTramThang = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    LaDungThu = table.Column<bool>(type: "bit", nullable: false),
                    SoNgayDungThu = table.Column<int>(type: "int", nullable: false),
                    GioiHanTram = table.Column<int>(type: "int", nullable: true),
                    GioiHanPhieuAiTramThang = table.Column<int>(type: "int", nullable: true),
                    GioiHanNhanVienTram = table.Column<int>(type: "int", nullable: true),
                    TinhNang = table.Column<int>(type: "int", nullable: false),
                    DangBan = table.Column<bool>(type: "bit", nullable: false),
                    LienHe = table.Column<bool>(type: "bit", nullable: false),
                    ThuTu = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Plans", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SubscriptionHistories",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    Loai = table.Column<int>(type: "int", nullable: false),
                    PlanId = table.Column<int>(type: "int", nullable: true),
                    TenGoi = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    HetHanCu = table.Column<DateTime>(type: "date", nullable: true),
                    HetHanMoi = table.Column<DateTime>(type: "date", nullable: true),
                    InvoiceId = table.Column<long>(type: "bigint", nullable: true),
                    GhiChu = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    NguoiThucHien = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    ThoiGian = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SubscriptionHistories", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Invoices",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    Ma = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: true),
                    PlanId = table.Column<int>(type: "int", nullable: false),
                    TenGoi = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    SoTram = table.Column<int>(type: "int", nullable: false),
                    SoThang = table.Column<int>(type: "int", nullable: false),
                    ChiTiet = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    TienTruocGiam = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    PhanTramGiam = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    TienGiam = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    ThueSuatPhanTram = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    TienThue = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    TongTien = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    DaTra = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    TrangThai = table.Column<int>(type: "int", nullable: false),
                    NgayTao = table.Column<DateTime>(type: "datetime2", nullable: false),
                    HanThanhToan = table.Column<DateTime>(type: "date", nullable: false),
                    NgayThanhToan = table.Column<DateTime>(type: "datetime2", nullable: true),
                    KyTu = table.Column<DateTime>(type: "date", nullable: true),
                    KyDen = table.Column<DateTime>(type: "date", nullable: true),
                    TuDongTao = table.Column<bool>(type: "bit", nullable: false),
                    NguoiTao = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    GhiChu = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    HoaDonTenDonVi = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    HoaDonMaSoThue = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: true),
                    HoaDonDiaChi = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    HoaDonEmail = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Invoices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Invoices_Plans_PlanId",
                        column: x => x.PlanId,
                        principalTable: "Plans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Invoices_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Payments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    InvoiceId = table.Column<long>(type: "bigint", nullable: true),
                    SoTien = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    Nguon = table.Column<int>(type: "int", nullable: false),
                    MaGiaoDich = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: true),
                    NoiDung = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ThoiGian = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NguoiXacNhan = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    GhiChu = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Payments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Payments_Invoices_InvoiceId",
                        column: x => x.InvoiceId,
                        principalTable: "Invoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Tenants_HetHan",
                table: "Tenants",
                column: "HetHan");

            migrationBuilder.CreateIndex(
                name: "IX_Tenants_PlanId",
                table: "Tenants",
                column: "PlanId");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_Ma",
                table: "Invoices",
                column: "Ma",
                unique: true,
                filter: "[Ma] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_PlanId",
                table: "Invoices",
                column: "PlanId");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_TrangThai",
                table: "Invoices",
                columns: new[] { "TenantId", "TrangThai" });

            migrationBuilder.CreateIndex(
                name: "IX_Payments_InvoiceId",
                table: "Payments",
                column: "InvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_Payments_MaGiaoDich",
                table: "Payments",
                column: "MaGiaoDich",
                unique: true,
                filter: "[MaGiaoDich] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Payments_TenantId",
                table: "Payments",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Plans_Ma",
                table: "Plans",
                column: "Ma",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionHistories_TenantId",
                table: "SubscriptionHistories",
                column: "TenantId");

            migrationBuilder.AddForeignKey(
                name: "FK_Tenants_Plans_PlanId",
                table: "Tenants",
                column: "PlanId",
                principalTable: "Plans",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Tenants_Plans_PlanId",
                table: "Tenants");

            migrationBuilder.DropTable(
                name: "BillingSettings");

            migrationBuilder.DropTable(
                name: "Payments");

            migrationBuilder.DropTable(
                name: "SubscriptionHistories");

            migrationBuilder.DropTable(
                name: "Invoices");

            migrationBuilder.DropTable(
                name: "Plans");

            migrationBuilder.DropIndex(
                name: "IX_Tenants_HetHan",
                table: "Tenants");

            migrationBuilder.DropIndex(
                name: "IX_Tenants_PlanId",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "DaGiaHanDungThu",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "HetHan",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "HoaDonDiaChi",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "HoaDonEmail",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "HoaDonMaSoThue",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "HoaDonTenDonVi",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "LaDungThu",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "PlanId",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "SoTramDangKy",
                table: "Tenants");
        }
    }
}
