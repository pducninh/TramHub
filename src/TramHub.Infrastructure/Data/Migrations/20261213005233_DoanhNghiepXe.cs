using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class DoanhNghiepXe : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "LoaiQua",
                table: "Rewards",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "BienSo",
                table: "PointClaims",
                type: "varchar(12)",
                unicode: false,
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "HeSoDiem",
                table: "PointClaims",
                type: "decimal(4,2)",
                precision: 4,
                scale: 2,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.CreateTable(
                name: "CustomerVehicles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    BienSo = table.Column<string>(type: "varchar(12)", unicode: false, maxLength: 12, nullable: false),
                    NgayThem = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LanDungCuoi = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerVehicles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomerVehicles_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FleetCompanies",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    Ten = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    MaSoThue = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: true),
                    NguoiLienHe = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    SoDienThoai = table.Column<string>(type: "varchar(15)", unicode: false, maxLength: 15, nullable: true),
                    Email = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    NgayKy = table.Column<DateTime>(type: "datetime2", nullable: true),
                    GhiChu = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    HeSoDiem = table.Column<decimal>(type: "decimal(4,2)", precision: 4, scale: 2, nullable: false, defaultValue: 1m),
                    DangHoatDong = table.Column<bool>(type: "bit", nullable: false),
                    NgayTao = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FleetCompanies", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FleetDrivers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    FleetCompanyId = table.Column<int>(type: "int", nullable: false),
                    SoDienThoai = table.Column<string>(type: "varchar(15)", unicode: false, maxLength: 15, nullable: false),
                    HoTen = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    NgayThem = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FleetDrivers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FleetDrivers_FleetCompanies_FleetCompanyId",
                        column: x => x.FleetCompanyId,
                        principalTable: "FleetCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FleetVehicles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    FleetCompanyId = table.Column<int>(type: "int", nullable: false),
                    BienSo = table.Column<string>(type: "varchar(12)", unicode: false, maxLength: 12, nullable: false),
                    GhiChu = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    NgayThem = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FleetVehicles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FleetVehicles_FleetCompanies_FleetCompanyId",
                        column: x => x.FleetCompanyId,
                        principalTable: "FleetCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PointClaims_TenantId_BienSo",
                table: "PointClaims",
                columns: new[] { "TenantId", "BienSo" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerVehicles_BienSo",
                table: "CustomerVehicles",
                column: "BienSo");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerVehicles_CustomerId_BienSo",
                table: "CustomerVehicles",
                columns: new[] { "CustomerId", "BienSo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FleetCompanies_TenantId_Ten",
                table: "FleetCompanies",
                columns: new[] { "TenantId", "Ten" });

            migrationBuilder.CreateIndex(
                name: "IX_FleetDrivers_FleetCompanyId",
                table: "FleetDrivers",
                column: "FleetCompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_FleetDrivers_TenantId_SoDienThoai",
                table: "FleetDrivers",
                columns: new[] { "TenantId", "SoDienThoai" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FleetVehicles_FleetCompanyId",
                table: "FleetVehicles",
                column: "FleetCompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_FleetVehicles_TenantId_BienSo",
                table: "FleetVehicles",
                columns: new[] { "TenantId", "BienSo" },
                unique: true);

            // Một lần: đoán loại cho quà đã có theo tên (giống RewardCategories.Guess, so không dấu). Chủ trạm sửa lại được ở trang Quà.
            // Bọc EXEC: script idempotent của EF là MỘT lô lệnh — câu UPDATE dùng cột LoaiQua phải biên dịch lúc chạy, sau khi cột đã được thêm.
            const string doanLoaiQua = """
                UPDATE Rewards SET LoaiQua = CASE
                    WHEN Ten COLLATE Latin1_General_CI_AI LIKE N'%rua xe%' OR Ten COLLATE Latin1_General_CI_AI LIKE N'%wash%' THEN 1
                    WHEN Ten COLLATE Latin1_General_CI_AI LIKE N'%ca phe%' OR Ten COLLATE Latin1_General_CI_AI LIKE N'%cafe%'
                      OR Ten COLLATE Latin1_General_CI_AI LIKE N'%coffee%' OR Ten COLLATE Latin1_General_CI_AI LIKE N'%latte%' THEN 2
                    WHEN Ten COLLATE Latin1_General_CI_AI LIKE N'%nuoc%' OR Ten COLLATE Latin1_General_CI_AI LIKE N'%tra sua%'
                      OR Ten COLLATE Latin1_General_CI_AI LIKE N'%sinh to%' OR Ten COLLATE Latin1_General_CI_AI LIKE N'%pepsi%'
                      OR Ten COLLATE Latin1_General_CI_AI LIKE N'%coca%' OR Ten COLLATE Latin1_General_CI_AI LIKE N'%sting%' THEN 3
                    WHEN Ten COLLATE Latin1_General_CI_AI LIKE N'%banh%' OR Ten COLLATE Latin1_General_CI_AI LIKE N'%com %'
                      OR Ten COLLATE Latin1_General_CI_AI LIKE N'%pho %' OR Ten COLLATE Latin1_General_CI_AI LIKE N'%đo an%'
                      OR Ten COLLATE Latin1_General_CI_AI LIKE N'%mon an%' OR Ten COLLATE Latin1_General_CI_AI LIKE N'%xoi%' THEN 4
                    WHEN Ten COLLATE Latin1_General_CI_AI LIKE N'%qua tang%' OR Ten COLLATE Latin1_General_CI_AI LIKE N'%voucher%'
                      OR Ten COLLATE Latin1_General_CI_AI LIKE N'%phu kien%' OR Ten COLLATE Latin1_General_CI_AI LIKE N'%moc khoa%' THEN 5
                    ELSE 0 END
                WHERE LoaiQua = 0;
                """;
            migrationBuilder.Sql("EXEC(N'" + doanLoaiQua.Replace("'", "''") + "')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CustomerVehicles");

            migrationBuilder.DropTable(
                name: "FleetDrivers");

            migrationBuilder.DropTable(
                name: "FleetVehicles");

            migrationBuilder.DropTable(
                name: "FleetCompanies");

            migrationBuilder.DropIndex(
                name: "IX_PointClaims_TenantId_BienSo",
                table: "PointClaims");

            migrationBuilder.DropColumn(
                name: "LoaiQua",
                table: "Rewards");

            migrationBuilder.DropColumn(
                name: "BienSo",
                table: "PointClaims");

            migrationBuilder.DropColumn(
                name: "HeSoDiem",
                table: "PointClaims");
        }
    }
}
