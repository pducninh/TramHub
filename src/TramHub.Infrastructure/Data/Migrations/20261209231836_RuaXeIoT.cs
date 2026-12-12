using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RuaXeIoT : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CarWashBays",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    StationId = table.Column<int>(type: "int", nullable: false),
                    MaThietBi = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    TenKhoang = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    MoTa = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    DeviceSecretHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    DangHoatDong = table.Column<bool>(type: "bit", nullable: false),
                    LanCuoiOnline = table.Column<DateTime>(type: "datetime2", nullable: true),
                    TrangThaiThietBi = table.Column<int>(type: "int", nullable: false),
                    IpGanNhat = table.Column<string>(type: "varchar(45)", unicode: false, maxLength: 45, nullable: true),
                    FirmwareVersion = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    NgayTao = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CarWashBays", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CarWashBays_Stations_StationId",
                        column: x => x.StationId,
                        principalTable: "Stations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CarWashPackages",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    StationId = table.Column<int>(type: "int", nullable: true),
                    TenGoi = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    MoTa = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    ThoiLuongGiay = table.Column<int>(type: "int", nullable: false),
                    SoDiem = table.Column<int>(type: "int", nullable: false),
                    ThuTu = table.Column<int>(type: "int", nullable: false),
                    DangMo = table.Column<bool>(type: "bit", nullable: false),
                    NgayTao = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CarWashPackages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CarWashPackages_Stations_StationId",
                        column: x => x.StationId,
                        principalTable: "Stations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CarWashSessions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    StationId = table.Column<int>(type: "int", nullable: false),
                    BayId = table.Column<int>(type: "int", nullable: false),
                    PackageId = table.Column<int>(type: "int", nullable: true),
                    CustomerId = table.Column<int>(type: "int", nullable: true),
                    MaLuot = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    TenGoi = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    SoDiem = table.Column<int>(type: "int", nullable: false),
                    ThoiLuongGiay = table.Column<int>(type: "int", nullable: false),
                    PointHoldId = table.Column<long>(type: "bigint", nullable: true),
                    LedgerId = table.Column<long>(type: "bigint", nullable: true),
                    TrangThai = table.Column<int>(type: "int", nullable: false),
                    YeuCauDung = table.Column<bool>(type: "bit", nullable: false),
                    TaoLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    HetHanLenhLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    HetHanGiuDiemLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    BatDauLuc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    KetThucLuc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LyDoLoi = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    NguoiKichHoat = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CarWashSessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CarWashSessions_CarWashBays_BayId",
                        column: x => x.BayId,
                        principalTable: "CarWashBays",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CarWashSessions_CarWashPackages_PackageId",
                        column: x => x.PackageId,
                        principalTable: "CarWashPackages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_CarWashSessions_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CarWashSessions_Stations_StationId",
                        column: x => x.StationId,
                        principalTable: "Stations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CarWashBays_MaThietBi",
                table: "CarWashBays",
                column: "MaThietBi",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CarWashBays_StationId",
                table: "CarWashBays",
                column: "StationId");

            migrationBuilder.CreateIndex(
                name: "IX_CarWashBays_TenantId_StationId_DangHoatDong",
                table: "CarWashBays",
                columns: new[] { "TenantId", "StationId", "DangHoatDong" });

            migrationBuilder.CreateIndex(
                name: "IX_CarWashPackages_StationId",
                table: "CarWashPackages",
                column: "StationId");

            migrationBuilder.CreateIndex(
                name: "IX_CarWashPackages_TenantId_DangMo_ThuTu",
                table: "CarWashPackages",
                columns: new[] { "TenantId", "DangMo", "ThuTu" });

            migrationBuilder.CreateIndex(
                name: "IX_CarWashSessions_BayId_TrangThai_HetHanLenhLuc",
                table: "CarWashSessions",
                columns: new[] { "BayId", "TrangThai", "HetHanLenhLuc" });

            migrationBuilder.CreateIndex(
                name: "IX_CarWashSessions_CustomerId",
                table: "CarWashSessions",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_CarWashSessions_MaLuot",
                table: "CarWashSessions",
                column: "MaLuot",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CarWashSessions_PackageId",
                table: "CarWashSessions",
                column: "PackageId");

            migrationBuilder.CreateIndex(
                name: "IX_CarWashSessions_StationId",
                table: "CarWashSessions",
                column: "StationId");

            migrationBuilder.CreateIndex(
                name: "IX_CarWashSessions_TenantId_TaoLuc",
                table: "CarWashSessions",
                columns: new[] { "TenantId", "TaoLuc" });

            migrationBuilder.CreateIndex(
                name: "UX_CarWashSessions_BayId_Active",
                table: "CarWashSessions",
                column: "BayId",
                unique: true,
                filter: "[TrangThai] IN (0, 1)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CarWashSessions");

            migrationBuilder.DropTable(
                name: "CarWashBays");

            migrationBuilder.DropTable(
                name: "CarWashPackages");
        }
    }
}
