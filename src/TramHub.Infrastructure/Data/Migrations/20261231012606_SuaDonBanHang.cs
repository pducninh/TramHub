using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class SuaDonBanHang : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "InTamTinhLuc",
                table: "PosOrders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "TienKhachDua",
                table: "PosOrders",
                type: "decimal(14,0)",
                precision: 14,
                scale: 0,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PosSoldOuts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    StationId = table.Column<int>(type: "int", nullable: false),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    Den = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NguoiBao = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PosSoldOuts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PosSoldOuts_PosProducts_ProductId",
                        column: x => x.ProductId,
                        principalTable: "PosProducts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PosVoids",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    StationId = table.Column<int>(type: "int", nullable: false),
                    ShopId = table.Column<int>(type: "int", nullable: true),
                    OrderId = table.Column<long>(type: "bigint", nullable: false),
                    SoHoaDon = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    Viec = table.Column<int>(type: "int", nullable: false),
                    Mon = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    SoTien = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    LyDo = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    SauTamTinh = table.Column<bool>(type: "bit", nullable: false),
                    NguoiLam = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    NguoiLamId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    Luc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PosVoids", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PosSoldOuts_ProductId",
                table: "PosSoldOuts",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_PosSoldOuts_StationId_ProductId",
                table: "PosSoldOuts",
                columns: new[] { "StationId", "ProductId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PosVoids_TenantId_Luc",
                table: "PosVoids",
                columns: new[] { "TenantId", "Luc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PosSoldOuts");

            migrationBuilder.DropTable(
                name: "PosVoids");

            migrationBuilder.DropColumn(
                name: "InTamTinhLuc",
                table: "PosOrders");

            migrationBuilder.DropColumn(
                name: "TienKhachDua",
                table: "PosOrders");
        }
    }
}
