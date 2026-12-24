using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class MayRuaXe : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ThietBi",
                table: "CarWashSessions",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "ThietBi",
                table: "CarWashPackages",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "ThietBi",
                table: "CarWashBays",
                type: "int",
                nullable: false,
                defaultValue: 1);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ThietBi",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "ThietBi",
                table: "CarWashPackages");

            migrationBuilder.DropColumn(
                name: "ThietBi",
                table: "CarWashBays");
        }
    }
}
