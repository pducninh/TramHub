using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class GoiMonTaiBan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "GopVaoId",
                table: "PosOrders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "NhanDonLuc",
                table: "PosOrders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PhucVuXongLuc",
                table: "PosOrders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TableId",
                table: "PosOrders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TenKhach",
                table: "PosOrders",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NguoiGoi",
                table: "PosOrderLines",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PosTables",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    StationId = table.Column<int>(type: "int", nullable: false),
                    ShopId = table.Column<int>(type: "int", nullable: true),
                    Ten = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    KhuVuc = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    ThuTu = table.Column<int>(type: "int", nullable: false),
                    Ma = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: false),
                    DangDung = table.Column<bool>(type: "bit", nullable: false),
                    GoiLuc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    GoiViec = table.Column<int>(type: "int", nullable: false),
                    NgayTao = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PosTables", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PosTables_PosShops_ShopId",
                        column: x => x.ShopId,
                        principalTable: "PosShops",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PosTables_Stations_StationId",
                        column: x => x.StationId,
                        principalTable: "Stations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PosOrders_TableId",
                table: "PosOrders",
                column: "TableId");

            migrationBuilder.CreateIndex(
                name: "IX_PosTables_Ma",
                table: "PosTables",
                column: "Ma",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PosTables_ShopId",
                table: "PosTables",
                column: "ShopId");

            migrationBuilder.CreateIndex(
                name: "IX_PosTables_StationId",
                table: "PosTables",
                column: "StationId");

            migrationBuilder.CreateIndex(
                name: "IX_PosTables_TenantId_StationId_ShopId_DangDung",
                table: "PosTables",
                columns: new[] { "TenantId", "StationId", "ShopId", "DangDung" });

            migrationBuilder.AddForeignKey(
                name: "FK_PosOrders_PosTables_TableId",
                table: "PosOrders",
                column: "TableId",
                principalTable: "PosTables",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PosOrders_PosTables_TableId",
                table: "PosOrders");

            migrationBuilder.DropTable(
                name: "PosTables");

            migrationBuilder.DropIndex(
                name: "IX_PosOrders_TableId",
                table: "PosOrders");

            migrationBuilder.DropColumn(
                name: "GopVaoId",
                table: "PosOrders");

            migrationBuilder.DropColumn(
                name: "NhanDonLuc",
                table: "PosOrders");

            migrationBuilder.DropColumn(
                name: "PhucVuXongLuc",
                table: "PosOrders");

            migrationBuilder.DropColumn(
                name: "TableId",
                table: "PosOrders");

            migrationBuilder.DropColumn(
                name: "TenKhach",
                table: "PosOrders");

            migrationBuilder.DropColumn(
                name: "NguoiGoi",
                table: "PosOrderLines");
        }
    }
}
