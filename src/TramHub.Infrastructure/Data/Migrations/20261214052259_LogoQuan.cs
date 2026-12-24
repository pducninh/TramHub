using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class LogoQuan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "GioMoCua",
                table: "PosShops",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LogoTep",
                table: "PosShops",
                type: "varchar(32)",
                unicode: false,
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MoTa",
                table: "PosShops",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LogoTep",
                table: "PosSettings",
                type: "varchar(32)",
                unicode: false,
                maxLength: 32,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GioMoCua",
                table: "PosShops");

            migrationBuilder.DropColumn(
                name: "LogoTep",
                table: "PosShops");

            migrationBuilder.DropColumn(
                name: "MoTa",
                table: "PosShops");

            migrationBuilder.DropColumn(
                name: "LogoTep",
                table: "PosSettings");
        }
    }
}
