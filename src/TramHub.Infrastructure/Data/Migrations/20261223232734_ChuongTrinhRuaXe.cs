using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ChuongTrinhRuaXe : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "LoiCapNhat",
                table: "CarWashBays",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CarWashFirmwares",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PhienBan = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    TenTep = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    KichThuoc = table.Column<int>(type: "int", nullable: false),
                    Sha256 = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    ChuKy = table.Column<string>(type: "varchar(200)", unicode: false, maxLength: 200, nullable: false),
                    GhiChu = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    TrangThai = table.Column<int>(type: "int", nullable: false),
                    MaThietBiThuNghiem = table.Column<string>(type: "varchar(500)", unicode: false, maxLength: 500, nullable: true),
                    TaiLenLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NguoiTaiLen = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CarWashFirmwares", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CarWashFirmwares_PhienBan",
                table: "CarWashFirmwares",
                column: "PhienBan",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CarWashFirmwares");

            migrationBuilder.DropColumn(
                name: "LoiCapNhat",
                table: "CarWashBays");
        }
    }
}
