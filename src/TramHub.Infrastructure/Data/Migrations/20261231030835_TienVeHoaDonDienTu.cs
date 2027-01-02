using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class TienVeHoaDonDienTu : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SePayKhoaHash",
                table: "PosShops",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SePayKhoaLuc",
                table: "PosShops",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SePayTinCuoiLuc",
                table: "PosShops",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SePayKhoaHash",
                table: "PosSettings",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SePayKhoaLuc",
                table: "PosSettings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SePayTinCuoiLuc",
                table: "PosSettings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ThueSuat",
                table: "PosProducts",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PosBankPayments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    ShopId = table.Column<int>(type: "int", nullable: true),
                    MaGiaoDich = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    SoTien = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    NoiDung = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ThoiGianGiaoDich = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NhanLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    OrderId = table.Column<long>(type: "bigint", nullable: true),
                    KetQua = table.Column<int>(type: "int", nullable: false),
                    GhiChu = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    XuLyLuc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NguoiXuLy = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PosBankPayments", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PosEInvoiceConfigs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    ShopId = table.Column<int>(type: "int", nullable: true),
                    DangBat = table.Column<bool>(type: "bit", nullable: false),
                    ChayThu = table.Column<bool>(type: "bit", nullable: false),
                    ClientId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SecretMaHoa = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    TaiKhoanId = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    NhaCungCap = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    MauSo = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: true),
                    KyHieu = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: true),
                    ThueSuat = table.Column<int>(type: "int", nullable: false),
                    TuXuat = table.Column<bool>(type: "bit", nullable: false),
                    LoiCuoi = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PosEInvoiceConfigs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PosEInvoiceConfigs_PosShops_ShopId",
                        column: x => x.ShopId,
                        principalTable: "PosShops",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PosEInvoices",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    StationId = table.Column<int>(type: "int", nullable: false),
                    ShopId = table.Column<int>(type: "int", nullable: true),
                    OrderId = table.Column<long>(type: "bigint", nullable: false),
                    SoHoaDon = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    TongTien = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    TienThue = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    TrangThai = table.Column<int>(type: "int", nullable: false),
                    ChayThu = table.Column<bool>(type: "bit", nullable: false),
                    NguoiMua = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    TenDonVi = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: true),
                    MaSoThue = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: true),
                    DiaChi = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Email = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    MaTheoDoi = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: true),
                    SoHddt = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    MauSo = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: true),
                    KyHieu = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    NgayXuat = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PdfUrl = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Loi = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    TaoLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LanToi = table.Column<DateTime>(type: "datetime2", nullable: false),
                    GuiLuc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SoLanThu = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PosEInvoices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PosEInvoices_PosOrders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "PosOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PosBankPayments_OrderId",
                table: "PosBankPayments",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_PosBankPayments_TenantId_ShopId_MaGiaoDich",
                table: "PosBankPayments",
                columns: new[] { "TenantId", "ShopId", "MaGiaoDich" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PosEInvoiceConfigs_ShopId",
                table: "PosEInvoiceConfigs",
                column: "ShopId");

            migrationBuilder.CreateIndex(
                name: "IX_PosEInvoiceConfigs_TenantId_ShopId",
                table: "PosEInvoiceConfigs",
                columns: new[] { "TenantId", "ShopId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PosEInvoices_OrderId",
                table: "PosEInvoices",
                column: "OrderId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PosEInvoices_TenantId_ShopId_TaoLuc",
                table: "PosEInvoices",
                columns: new[] { "TenantId", "ShopId", "TaoLuc" });

            migrationBuilder.CreateIndex(
                name: "IX_PosEInvoices_TrangThai_LanToi",
                table: "PosEInvoices",
                columns: new[] { "TrangThai", "LanToi" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PosBankPayments");

            migrationBuilder.DropTable(
                name: "PosEInvoiceConfigs");

            migrationBuilder.DropTable(
                name: "PosEInvoices");

            migrationBuilder.DropColumn(
                name: "SePayKhoaHash",
                table: "PosShops");

            migrationBuilder.DropColumn(
                name: "SePayKhoaLuc",
                table: "PosShops");

            migrationBuilder.DropColumn(
                name: "SePayTinCuoiLuc",
                table: "PosShops");

            migrationBuilder.DropColumn(
                name: "SePayKhoaHash",
                table: "PosSettings");

            migrationBuilder.DropColumn(
                name: "SePayKhoaLuc",
                table: "PosSettings");

            migrationBuilder.DropColumn(
                name: "SePayTinCuoiLuc",
                table: "PosSettings");

            migrationBuilder.DropColumn(
                name: "ThueSuat",
                table: "PosProducts");
        }
    }
}
