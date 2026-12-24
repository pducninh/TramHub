using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class TangTruong : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ThuongGioiThieuDiem",
                table: "Tenants",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "GioiThieuBoiId",
                table: "Customers",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MaGioiThieu",
                table: "Customers",
                type: "varchar(10)",
                unicode: false,
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ThuongGioiThieuLuc",
                table: "Customers",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "StationReviews",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    StationId = table.Column<int>(type: "int", nullable: false),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    SoSao = table.Column<int>(type: "int", nullable: false),
                    NhanXet = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    TaoLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SuaLuc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    An = table.Column<bool>(type: "bit", nullable: false),
                    PhanHoi = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    PhanHoiLuc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StationReviews", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StationReviews_Stations_StationId",
                        column: x => x.StationId,
                        principalTable: "Stations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Customers_GioiThieuBoiId_ThuongGioiThieuLuc",
                table: "Customers",
                columns: new[] { "GioiThieuBoiId", "ThuongGioiThieuLuc" });

            migrationBuilder.CreateIndex(
                name: "IX_Customers_MaGioiThieu",
                table: "Customers",
                column: "MaGioiThieu",
                unique: true,
                filter: "[MaGioiThieu] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_StationReviews_StationId_CustomerId",
                table: "StationReviews",
                columns: new[] { "StationId", "CustomerId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StationReviews_TenantId_TaoLuc",
                table: "StationReviews",
                columns: new[] { "TenantId", "TaoLuc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StationReviews");

            migrationBuilder.DropIndex(
                name: "IX_Customers_GioiThieuBoiId_ThuongGioiThieuLuc",
                table: "Customers");

            migrationBuilder.DropIndex(
                name: "IX_Customers_MaGioiThieu",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "ThuongGioiThieuDiem",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "GioiThieuBoiId",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "MaGioiThieu",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "ThuongGioiThieuLuc",
                table: "Customers");
        }
    }
}
