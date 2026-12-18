using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class TienRuaXeSePay : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SePayKhoaHash",
                table: "CarWashSettings",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SePayKhoaLuc",
                table: "CarWashSettings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SePayTinCuoiLuc",
                table: "CarWashSettings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "NhanTienLuc",
                table: "CarWashSessions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CarWashPayments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    MaGiaoDich = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                    SoTien = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                    NoiDung = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ThoiGianGiaoDich = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NhanLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SessionId = table.Column<long>(type: "bigint", nullable: true),
                    KetQua = table.Column<int>(type: "int", nullable: false),
                    GhiChu = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    XuLyLuc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NguoiXuLy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CarWashPayments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CarWashPayments_CarWashSessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "CarWashSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CarWashPayments_SessionId",
                table: "CarWashPayments",
                column: "SessionId");

            migrationBuilder.CreateIndex(
                name: "IX_CarWashPayments_TenantId_MaGiaoDich",
                table: "CarWashPayments",
                columns: new[] { "TenantId", "MaGiaoDich" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CarWashPayments_TenantId_NhanLuc",
                table: "CarWashPayments",
                columns: new[] { "TenantId", "NhanLuc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CarWashPayments");

            migrationBuilder.DropColumn(
                name: "SePayKhoaHash",
                table: "CarWashSettings");

            migrationBuilder.DropColumn(
                name: "SePayKhoaLuc",
                table: "CarWashSettings");

            migrationBuilder.DropColumn(
                name: "SePayTinCuoiLuc",
                table: "CarWashSettings");

            migrationBuilder.DropColumn(
                name: "NhanTienLuc",
                table: "CarWashSessions");
        }
    }
}
