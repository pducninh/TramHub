using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class KhoGiaVonBanHang : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "GiaVon",
                table: "PosProducts",
                type: "decimal(14,0)",
                precision: 14,
                scale: 0,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MucSapHet",
                table: "PosProducts",
                type: "int",
                nullable: false,
                defaultValue: 5);

            migrationBuilder.AddColumn<bool>(
                name: "TheoDoiKho",
                table: "PosProducts",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "TruKhoLuc",
                table: "PosOrders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "GiaVon",
                table: "PosOrderLines",
                type: "decimal(14,0)",
                precision: 14,
                scale: 0,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "GiaVon",
                table: "PosOptions",
                type: "decimal(14,0)",
                precision: 14,
                scale: 0,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "PosPurchases",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    StationId = table.Column<int>(type: "int", nullable: false),
                    ShopId = table.Column<int>(type: "int", nullable: true),
                    NhaCungCap = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    TongTien = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    NguoiNhap = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    Luc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    HuyLuc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NguoiHuy = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    CashEntryId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PosPurchases", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PosStocks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    StationId = table.Column<int>(type: "int", nullable: false),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    Ton = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PosStocks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PosStocks_PosProducts_ProductId",
                        column: x => x.ProductId,
                        principalTable: "PosProducts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PosStockMoves",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    StationId = table.Column<int>(type: "int", nullable: false),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    Loai = table.Column<int>(type: "int", nullable: false),
                    SoLuong = table.Column<int>(type: "int", nullable: false),
                    TonSau = table.Column<int>(type: "int", nullable: false),
                    DonGia = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: true),
                    OrderId = table.Column<long>(type: "bigint", nullable: true),
                    PurchaseId = table.Column<int>(type: "int", nullable: true),
                    GhiChu = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    NguoiLam = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    Luc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PosStockMoves", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PosStockMoves_PosProducts_ProductId",
                        column: x => x.ProductId,
                        principalTable: "PosProducts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PosStockMoves_PosPurchases_PurchaseId",
                        column: x => x.PurchaseId,
                        principalTable: "PosPurchases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PosPurchases_TenantId_StationId_ShopId_Luc",
                table: "PosPurchases",
                columns: new[] { "TenantId", "StationId", "ShopId", "Luc" });

            migrationBuilder.CreateIndex(
                name: "IX_PosStockMoves_OrderId_ProductId_Loai",
                table: "PosStockMoves",
                columns: new[] { "OrderId", "ProductId", "Loai" },
                unique: true,
                filter: "[OrderId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PosStockMoves_ProductId",
                table: "PosStockMoves",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_PosStockMoves_PurchaseId",
                table: "PosStockMoves",
                column: "PurchaseId");

            migrationBuilder.CreateIndex(
                name: "IX_PosStockMoves_TenantId_StationId_ProductId_Id",
                table: "PosStockMoves",
                columns: new[] { "TenantId", "StationId", "ProductId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_PosStocks_ProductId",
                table: "PosStocks",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_PosStocks_StationId_ProductId",
                table: "PosStocks",
                columns: new[] { "StationId", "ProductId" },
                unique: true);

            // Hóa đơn đã thu trước khi có kho: coi như đã xử lý, không trừ kho lùi về trước.
            migrationBuilder.Sql("EXEC(N'UPDATE PosOrders SET TruKhoLuc = ThanhToanLuc WHERE ThanhToanLuc IS NOT NULL')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PosStockMoves");

            migrationBuilder.DropTable(
                name: "PosStocks");

            migrationBuilder.DropTable(
                name: "PosPurchases");

            migrationBuilder.DropColumn(
                name: "GiaVon",
                table: "PosProducts");

            migrationBuilder.DropColumn(
                name: "MucSapHet",
                table: "PosProducts");

            migrationBuilder.DropColumn(
                name: "TheoDoiKho",
                table: "PosProducts");

            migrationBuilder.DropColumn(
                name: "TruKhoLuc",
                table: "PosOrders");

            migrationBuilder.DropColumn(
                name: "GiaVon",
                table: "PosOrderLines");

            migrationBuilder.DropColumn(
                name: "GiaVon",
                table: "PosOptions");
        }
    }
}
