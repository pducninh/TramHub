using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class QuanTaiTram : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ShopId",
                table: "PosProducts",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ShopId",
                table: "PosOrders",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PosShops",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    StationId = table.Column<int>(type: "int", nullable: false),
                    Ten = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Loai = table.Column<int>(type: "int", nullable: false),
                    LaCuaChuTram = table.Column<bool>(type: "bit", nullable: false),
                    ChuQuan = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    SoDienThoai = table.Column<string>(type: "varchar(15)", unicode: false, maxLength: 15, nullable: true),
                    TichDiemMoiVnd = table.Column<int>(type: "int", nullable: true),
                    NhanGoiMonTaiXe = table.Column<bool>(type: "bit", nullable: false),
                    DangHoatDong = table.Column<bool>(type: "bit", nullable: false),
                    NgayTao = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PosShops", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PosShops_Stations_StationId",
                        column: x => x.StationId,
                        principalTable: "Stations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PosShopStaffs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    ShopId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    LaQuanLy = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PosShopStaffs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PosShopStaffs_PosShops_ShopId",
                        column: x => x.ShopId,
                        principalTable: "PosShops",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PosProducts_ShopId",
                table: "PosProducts",
                column: "ShopId");

            migrationBuilder.CreateIndex(
                name: "IX_PosOrders_ShopId",
                table: "PosOrders",
                column: "ShopId");

            migrationBuilder.CreateIndex(
                name: "IX_PosOrders_TenantId_ShopId_TrangThai_ThanhToanLuc",
                table: "PosOrders",
                columns: new[] { "TenantId", "ShopId", "TrangThai", "ThanhToanLuc" });

            migrationBuilder.CreateIndex(
                name: "IX_PosShops_StationId",
                table: "PosShops",
                column: "StationId");

            migrationBuilder.CreateIndex(
                name: "IX_PosShops_TenantId_StationId",
                table: "PosShops",
                columns: new[] { "TenantId", "StationId" });

            migrationBuilder.CreateIndex(
                name: "IX_PosShopStaffs_ShopId_UserId",
                table: "PosShopStaffs",
                columns: new[] { "ShopId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PosShopStaffs_UserId",
                table: "PosShopStaffs",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_PosOrders_PosShops_ShopId",
                table: "PosOrders",
                column: "ShopId",
                principalTable: "PosShops",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_PosProducts_PosShops_ShopId",
                table: "PosProducts",
                column: "ShopId",
                principalTable: "PosShops",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PosOrders_PosShops_ShopId",
                table: "PosOrders");

            migrationBuilder.DropForeignKey(
                name: "FK_PosProducts_PosShops_ShopId",
                table: "PosProducts");

            migrationBuilder.DropTable(
                name: "PosShopStaffs");

            migrationBuilder.DropTable(
                name: "PosShops");

            migrationBuilder.DropIndex(
                name: "IX_PosProducts_ShopId",
                table: "PosProducts");

            migrationBuilder.DropIndex(
                name: "IX_PosOrders_ShopId",
                table: "PosOrders");

            migrationBuilder.DropIndex(
                name: "IX_PosOrders_TenantId_ShopId_TrangThai_ThanhToanLuc",
                table: "PosOrders");

            migrationBuilder.DropColumn(
                name: "ShopId",
                table: "PosProducts");

            migrationBuilder.DropColumn(
                name: "ShopId",
                table: "PosOrders");
        }
    }
}
