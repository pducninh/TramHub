using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class QuanDiemQua : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "QuanId",
                table: "Rewards",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "TraQuanVnd",
                table: "Rewards",
                type: "decimal(14,0)",
                precision: 14,
                scale: 0,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "NhanTraBangDiem",
                table: "PosShops",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "TraDiemToiDaPhanTram",
                table: "PosShops",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PosShopPayouts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    ShopId = table.Column<int>(type: "int", nullable: false),
                    Thang = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SoDon = table.Column<int>(type: "int", nullable: false),
                    DoanhThu = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    DiemTru = table.Column<int>(type: "int", nullable: false),
                    TienTruBangDiem = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    DiemCong = table.Column<int>(type: "int", nullable: false),
                    TienDiemCong = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    SoQua = table.Column<int>(type: "int", nullable: false),
                    TienQua = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    GiaTriMotDiemVnd = table.Column<int>(type: "int", nullable: false),
                    SoTien = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    CashEntryId = table.Column<long>(type: "bigint", nullable: true),
                    GhiChu = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    NguoiChot = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    ChotLuc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PosShopPayouts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PosShopPayouts_PosShops_ShopId",
                        column: x => x.ShopId,
                        principalTable: "PosShops",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Rewards_QuanId",
                table: "Rewards",
                column: "QuanId");

            migrationBuilder.CreateIndex(
                name: "IX_PosShopPayouts_ShopId_Thang",
                table: "PosShopPayouts",
                columns: new[] { "ShopId", "Thang" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PosShopPayouts_TenantId_Thang",
                table: "PosShopPayouts",
                columns: new[] { "TenantId", "Thang" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PosShopPayouts");

            migrationBuilder.DropIndex(
                name: "IX_Rewards_QuanId",
                table: "Rewards");

            migrationBuilder.DropColumn(
                name: "QuanId",
                table: "Rewards");

            migrationBuilder.DropColumn(
                name: "TraQuanVnd",
                table: "Rewards");

            migrationBuilder.DropColumn(
                name: "NhanTraBangDiem",
                table: "PosShops");

            migrationBuilder.DropColumn(
                name: "TraDiemToiDaPhanTram",
                table: "PosShops");
        }
    }
}
