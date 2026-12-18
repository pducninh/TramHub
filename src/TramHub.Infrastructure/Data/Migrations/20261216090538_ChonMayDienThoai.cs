using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ChonMayDienThoai : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ChonMayLuc",
                table: "CarWashSessions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LenhChonMay",
                table: "CarWashSessions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "MayDangChay",
                table: "CarWashSessions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "MayYeuCau",
                table: "CarWashSessions",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ChonMayLuc",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "LenhChonMay",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "MayDangChay",
                table: "CarWashSessions");

            migrationBuilder.DropColumn(
                name: "MayYeuCau",
                table: "CarWashSessions");
        }
    }
}
