using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class PhieuTaiXeAnhTru : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ChoGuiAnhTru",
                table: "FleetCompanies",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "DriverCharges",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    StationId = table.Column<int>(type: "int", nullable: false),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    GuiLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AnhPath = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    AnhSha256 = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    AiNhaCungCap = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    AiModel = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    KwhAi = table.Column<decimal>(type: "decimal(10,3)", precision: 10, scale: 3, nullable: true),
                    Kwh = table.Column<decimal>(type: "decimal(10,3)", precision: 10, scale: 3, nullable: false),
                    CanKiemTra = table.Column<bool>(type: "bit", nullable: false),
                    TrangThai = table.Column<int>(type: "int", nullable: false),
                    SessionId = table.Column<long>(type: "bigint", nullable: true),
                    DiemCong = table.Column<int>(type: "int", nullable: true),
                    GhiChu = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    NgayXuLy = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NguoiXuLyId = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    NguoiXuLyTen = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverCharges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DriverCharges_ChargingSessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "ChargingSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DriverCharges_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DriverCharges_Stations_StationId",
                        column: x => x.StationId,
                        principalTable: "Stations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DriverCharges_AnhSha256",
                table: "DriverCharges",
                column: "AnhSha256",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DriverCharges_CustomerId_GuiLuc",
                table: "DriverCharges",
                columns: new[] { "CustomerId", "GuiLuc" });

            migrationBuilder.CreateIndex(
                name: "IX_DriverCharges_SessionId",
                table: "DriverCharges",
                column: "SessionId",
                unique: true,
                filter: "[SessionId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DriverCharges_StationId",
                table: "DriverCharges",
                column: "StationId");

            migrationBuilder.CreateIndex(
                name: "IX_DriverCharges_TenantId_TrangThai_GuiLuc",
                table: "DriverCharges",
                columns: new[] { "TenantId", "TrangThai", "GuiLuc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DriverCharges");

            migrationBuilder.DropColumn(
                name: "ChoGuiAnhTru",
                table: "FleetCompanies");
        }
    }
}
