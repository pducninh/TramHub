using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ViTienNapTruoc : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ChoNapTien",
                table: "Tenants",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<long>(
                name: "MoneyHoldId",
                table: "CarWashSessions",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MoneyHolds",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    SoTien = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    ReferenceId = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    TrangThai = table.Column<int>(type: "int", nullable: false),
                    TaoLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    HetHanLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    XuLyLuc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    GhiChu = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MoneyHolds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MoneyHolds_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MoneyLedgers",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    Loai = table.Column<int>(type: "int", nullable: false),
                    SoTien = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    ReferenceId = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                    HinhThuc = table.Column<int>(type: "int", nullable: true),
                    NguoiThuId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    NguoiThucHien = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    ChotCaId = table.Column<long>(type: "bigint", nullable: true),
                    GhiChu = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    ThoiGian = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MoneyLedgers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MoneyLedgers_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MoneyTopUps",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    Ma = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    SoTien = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    TrangThai = table.Column<int>(type: "int", nullable: false),
                    TaoLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    XuLyLuc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NganHangBaoLuc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MoneyTopUps", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MoneyTopUps_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CarWashSessions_MoneyHoldId",
                table: "CarWashSessions",
                column: "MoneyHoldId",
                filter: "[MoneyHoldId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MoneyHolds_CustomerId_TenantId_TrangThai",
                table: "MoneyHolds",
                columns: new[] { "CustomerId", "TenantId", "TrangThai" });

            migrationBuilder.CreateIndex(
                name: "IX_MoneyHolds_TenantId_ReferenceId",
                table: "MoneyHolds",
                columns: new[] { "TenantId", "ReferenceId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MoneyLedgers_CustomerId_TenantId",
                table: "MoneyLedgers",
                columns: new[] { "CustomerId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_MoneyLedgers_TenantId_NguoiThuId_ChotCaId",
                table: "MoneyLedgers",
                columns: new[] { "TenantId", "NguoiThuId", "ChotCaId" });

            migrationBuilder.CreateIndex(
                name: "IX_MoneyLedgers_TenantId_ReferenceId_Loai",
                table: "MoneyLedgers",
                columns: new[] { "TenantId", "ReferenceId", "Loai" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MoneyLedgers_TenantId_ThoiGian",
                table: "MoneyLedgers",
                columns: new[] { "TenantId", "ThoiGian" });

            migrationBuilder.CreateIndex(
                name: "IX_MoneyTopUps_CustomerId",
                table: "MoneyTopUps",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_MoneyTopUps_Ma",
                table: "MoneyTopUps",
                column: "Ma",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MoneyTopUps_TenantId_TrangThai_TaoLuc",
                table: "MoneyTopUps",
                columns: new[] { "TenantId", "TrangThai", "TaoLuc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MoneyHolds");

            migrationBuilder.DropTable(
                name: "MoneyLedgers");

            migrationBuilder.DropTable(
                name: "MoneyTopUps");

            migrationBuilder.DropIndex(
                name: "IX_CarWashSessions_MoneyHoldId",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "ChoNapTien",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "MoneyHoldId",
                table: "CarWashSessions");
        }
    }
}
