using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RuaXeThanhToan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CarWashSessions_TenantId_TaoLuc",
                table: "CarWashSessions");

            migrationBuilder.AddColumn<int>(
                name: "GiaTriMotDiemVnd",
                table: "CarWashSessions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "HinhThucThanhToan",
                table: "CarWashSessions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "NguoiXacNhanThanhToan",
                table: "CarWashSessions",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SoTien",
                table: "CarWashSessions",
                type: "decimal(18,0)",
                precision: 18,
                scale: 0,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTime>(
                name: "XacNhanThanhToanLuc",
                table: "CarWashSessions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "SoDiem",
                table: "CarWashPackages",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<decimal>(
                name: "GiaTien",
                table: "CarWashPackages",
                type: "decimal(18,0)",
                precision: 18,
                scale: 0,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CarWashSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    BankBin = table.Column<string>(type: "varchar(12)", unicode: false, maxLength: 12, nullable: true),
                    BankName = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    BankAccountNo = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: true),
                    BankAccountName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    ChoPhepThanhToanHonHop = table.Column<bool>(type: "bit", nullable: false),
                    GiaTriMotDiemVnd = table.Column<int>(type: "int", nullable: false),
                    CapNhatLuc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CarWashSettings", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CarWashSessions_TenantId_TrangThai_TaoLuc",
                table: "CarWashSessions",
                columns: new[] { "TenantId", "TrangThai", "TaoLuc" });

            migrationBuilder.CreateIndex(
                name: "IX_CarWashSettings_TenantId",
                table: "CarWashSettings",
                column: "TenantId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CarWashSettings");

            migrationBuilder.DropIndex(
                name: "IX_CarWashSessions_TenantId_TrangThai_TaoLuc",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "GiaTriMotDiemVnd",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "HinhThucThanhToan",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "NguoiXacNhanThanhToan",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "SoTien",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "XacNhanThanhToanLuc",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "GiaTien",
                table: "CarWashPackages");

            migrationBuilder.AlterColumn<int>(
                name: "SoDiem",
                table: "CarWashPackages",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_CarWashSessions_TenantId_TaoLuc",
                table: "CarWashSessions",
                columns: new[] { "TenantId", "TaoLuc" });
        }
    }
}
