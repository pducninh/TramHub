using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class TuyChonMonGiamGia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "GiamGiaToiDa",
                table: "PosShops",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "GiamGiaToiDa",
                table: "PosSettings",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "GiamGia",
                table: "PosOrders",
                type: "decimal(14,0)",
                precision: 14,
                scale: 0,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "GiamPhanTram",
                table: "PosOrders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "GiamSoTien",
                table: "PosOrders",
                type: "decimal(14,0)",
                precision: 14,
                scale: 0,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "KhuyenMaiId",
                table: "PosOrders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LyDoGiam",
                table: "PosOrders",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PhuThu",
                table: "PosOrders",
                type: "decimal(14,0)",
                precision: 14,
                scale: 0,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "TenPhuThu",
                table: "PosOrders",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GhiChu",
                table: "PosOrderLines",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TuyChon",
                table: "PosOrderLines",
                type: "nvarchar(250)",
                maxLength: 250,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PosOptionGroups",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    ShopId = table.Column<int>(type: "int", nullable: true),
                    Ten = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    ChonNhieu = table.Column<bool>(type: "bit", nullable: false),
                    BatBuoc = table.Column<bool>(type: "bit", nullable: false),
                    ThuTu = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PosOptionGroups", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PosOptionGroups_PosShops_ShopId",
                        column: x => x.ShopId,
                        principalTable: "PosShops",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PosPromotions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    ShopId = table.Column<int>(type: "int", nullable: true),
                    StationId = table.Column<int>(type: "int", nullable: true),
                    Ten = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    LaPhuThu = table.Column<bool>(type: "bit", nullable: false),
                    Ma = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: true),
                    PhanTram = table.Column<int>(type: "int", nullable: true),
                    SoTien = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: true),
                    ToiDa = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: true),
                    DonToiThieu = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    TuNgay = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DenNgay = table.Column<DateTime>(type: "datetime2", nullable: true),
                    TuPhut = table.Column<int>(type: "int", nullable: true),
                    DenPhut = table.Column<int>(type: "int", nullable: true),
                    Thu = table.Column<int>(type: "int", nullable: false),
                    SoLuot = table.Column<int>(type: "int", nullable: true),
                    DangBat = table.Column<bool>(type: "bit", nullable: false),
                    NgayTao = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PosPromotions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PosPromotions_PosShops_ShopId",
                        column: x => x.ShopId,
                        principalTable: "PosShops",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PosPromotions_Stations_StationId",
                        column: x => x.StationId,
                        principalTable: "Stations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PosOptions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    GroupId = table.Column<int>(type: "int", nullable: false),
                    Ten = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    GiaThem = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    ThuTu = table.Column<int>(type: "int", nullable: false),
                    DangBan = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PosOptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PosOptions_PosOptionGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "PosOptionGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PosProductOptions",
                columns: table => new
                {
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    GroupId = table.Column<int>(type: "int", nullable: false),
                    TenantId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PosProductOptions", x => new { x.ProductId, x.GroupId });
                    table.ForeignKey(
                        name: "FK_PosProductOptions_PosOptionGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "PosOptionGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PosProductOptions_PosProducts_ProductId",
                        column: x => x.ProductId,
                        principalTable: "PosProducts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PosOrders_KhuyenMaiId",
                table: "PosOrders",
                column: "KhuyenMaiId",
                filter: "[KhuyenMaiId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PosOptionGroups_ShopId",
                table: "PosOptionGroups",
                column: "ShopId");

            migrationBuilder.CreateIndex(
                name: "IX_PosOptionGroups_TenantId_ShopId",
                table: "PosOptionGroups",
                columns: new[] { "TenantId", "ShopId" });

            migrationBuilder.CreateIndex(
                name: "IX_PosOptions_GroupId",
                table: "PosOptions",
                column: "GroupId");

            migrationBuilder.CreateIndex(
                name: "IX_PosProductOptions_GroupId",
                table: "PosProductOptions",
                column: "GroupId");

            migrationBuilder.CreateIndex(
                name: "IX_PosPromotions_ShopId",
                table: "PosPromotions",
                column: "ShopId");

            migrationBuilder.CreateIndex(
                name: "IX_PosPromotions_StationId",
                table: "PosPromotions",
                column: "StationId");

            migrationBuilder.CreateIndex(
                name: "IX_PosPromotions_TenantId_ShopId_DangBat",
                table: "PosPromotions",
                columns: new[] { "TenantId", "ShopId", "DangBat" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PosOptions");

            migrationBuilder.DropTable(
                name: "PosProductOptions");

            migrationBuilder.DropTable(
                name: "PosPromotions");

            migrationBuilder.DropTable(
                name: "PosOptionGroups");

            migrationBuilder.DropIndex(
                name: "IX_PosOrders_KhuyenMaiId",
                table: "PosOrders");

            migrationBuilder.DropColumn(
                name: "GiamGiaToiDa",
                table: "PosShops");

            migrationBuilder.DropColumn(
                name: "GiamGiaToiDa",
                table: "PosSettings");

            migrationBuilder.DropColumn(
                name: "GiamGia",
                table: "PosOrders");

            migrationBuilder.DropColumn(
                name: "GiamPhanTram",
                table: "PosOrders");

            migrationBuilder.DropColumn(
                name: "GiamSoTien",
                table: "PosOrders");

            migrationBuilder.DropColumn(
                name: "KhuyenMaiId",
                table: "PosOrders");

            migrationBuilder.DropColumn(
                name: "LyDoGiam",
                table: "PosOrders");

            migrationBuilder.DropColumn(
                name: "PhuThu",
                table: "PosOrders");

            migrationBuilder.DropColumn(
                name: "TenPhuThu",
                table: "PosOrders");

            migrationBuilder.DropColumn(
                name: "GhiChu",
                table: "PosOrderLines");

            migrationBuilder.DropColumn(
                name: "TuyChon",
                table: "PosOrderLines");
        }
    }
}
