using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class BanHang : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PosOrders",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    StationId = table.Column<int>(type: "int", nullable: false),
                    SoHoaDon = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    Nguon = table.Column<int>(type: "int", nullable: false),
                    ViTri = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    TrangThai = table.Column<int>(type: "int", nullable: false),
                    TongTien = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    SoDiemTru = table.Column<int>(type: "int", nullable: false),
                    TienTruBangDiem = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    TienMat = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    ChuyenKhoan = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    SoDiemCong = table.Column<int>(type: "int", nullable: false),
                    CustomerId = table.Column<int>(type: "int", nullable: true),
                    SoDienThoai = table.Column<string>(type: "varchar(15)", unicode: false, maxLength: 15, nullable: true),
                    GhiChu = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    TaoLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ThanhToanLuc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NguoiThu = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    LyDoHuy = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PosOrders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PosOrders_Stations_StationId",
                        column: x => x.StationId,
                        principalTable: "Stations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PosProducts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    StationId = table.Column<int>(type: "int", nullable: true),
                    Ten = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Nhom = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Gia = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    ThuTu = table.Column<int>(type: "int", nullable: false),
                    DangBan = table.Column<bool>(type: "bit", nullable: false),
                    NgayTao = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PosProducts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PosProducts_Stations_StationId",
                        column: x => x.StationId,
                        principalTable: "Stations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PosSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    GiaTriMotDiemVnd = table.Column<int>(type: "int", nullable: false),
                    TichDiemMoiVnd = table.Column<int>(type: "int", nullable: false),
                    ChoGoiMonTaiXe = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PosSettings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PosOrderLines",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    OrderId = table.Column<long>(type: "bigint", nullable: false),
                    ProductId = table.Column<int>(type: "int", nullable: true),
                    TenMon = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    DonGia = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    SoLuong = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PosOrderLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PosOrderLines_PosOrders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "PosOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PosOrderLines_OrderId",
                table: "PosOrderLines",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_PosOrders_SoHoaDon",
                table: "PosOrders",
                column: "SoHoaDon",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PosOrders_StationId",
                table: "PosOrders",
                column: "StationId");

            migrationBuilder.CreateIndex(
                name: "IX_PosOrders_TenantId_StationId_TrangThai_TaoLuc",
                table: "PosOrders",
                columns: new[] { "TenantId", "StationId", "TrangThai", "TaoLuc" });

            migrationBuilder.CreateIndex(
                name: "IX_PosProducts_StationId",
                table: "PosProducts",
                column: "StationId");

            migrationBuilder.CreateIndex(
                name: "IX_PosProducts_TenantId_DangBan_ThuTu",
                table: "PosProducts",
                columns: new[] { "TenantId", "DangBan", "ThuTu" });

            migrationBuilder.CreateIndex(
                name: "IX_PosSettings_TenantId",
                table: "PosSettings",
                column: "TenantId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PosOrderLines");

            migrationBuilder.DropTable(
                name: "PosProducts");

            migrationBuilder.DropTable(
                name: "PosSettings");

            migrationBuilder.DropTable(
                name: "PosOrders");
        }
    }
}
