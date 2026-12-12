using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ZaloOaQr : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ZaloOaUrl",
                table: "Tenants",
                type: "varchar(300)",
                unicode: false,
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ZaloOaUrl",
                table: "Stations",
                type: "varchar(300)",
                unicode: false,
                maxLength: 300,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ZaloOaUrl",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "ZaloOaUrl",
                table: "Stations");
        }
    }
}
