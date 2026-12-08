using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EVStation.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class TramCongKhai : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CongSuatToiDaKw",
                table: "Stations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GioMoCua",
                table: "Stations",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HienThiCongKhai",
                table: "Stations",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<double>(
                name: "KinhDo",
                table: "Stations",
                type: "float",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MoTa",
                table: "Stations",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SoCongSac",
                table: "Stations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SoDienThoai",
                table: "Stations",
                type: "varchar(20)",
                unicode: false,
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TienIch",
                table: "Stations",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "TinhThanh",
                table: "Stations",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "ViDo",
                table: "Stations",
                type: "float",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CongSuatToiDaKw",
                table: "Stations");

            migrationBuilder.DropColumn(
                name: "GioMoCua",
                table: "Stations");

            migrationBuilder.DropColumn(
                name: "HienThiCongKhai",
                table: "Stations");

            migrationBuilder.DropColumn(
                name: "KinhDo",
                table: "Stations");

            migrationBuilder.DropColumn(
                name: "MoTa",
                table: "Stations");

            migrationBuilder.DropColumn(
                name: "SoCongSac",
                table: "Stations");

            migrationBuilder.DropColumn(
                name: "SoDienThoai",
                table: "Stations");

            migrationBuilder.DropColumn(
                name: "TienIch",
                table: "Stations");

            migrationBuilder.DropColumn(
                name: "TinhThanh",
                table: "Stations");

            migrationBuilder.DropColumn(
                name: "ViDo",
                table: "Stations");
        }
    }
}
