using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class WifiTram : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MatKhauWifi",
                table: "Stations",
                type: "nvarchar(63)",
                maxLength: 63,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TenWifi",
                table: "Stations",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MatKhauWifi",
                table: "Stations");

            migrationBuilder.DropColumn(
                name: "TenWifi",
                table: "Stations");
        }
    }
}
