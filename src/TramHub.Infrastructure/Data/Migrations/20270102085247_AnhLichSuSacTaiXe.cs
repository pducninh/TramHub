using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AnhLichSuSacTaiXe : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "AnhBatDau",
                table: "DriverCharges",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AnhMaPhien",
                table: "DriverCharges",
                type: "varchar(24)",
                unicode: false,
                maxLength: 24,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AnhBatDau",
                table: "DriverCharges");

            migrationBuilder.DropColumn(
                name: "AnhMaPhien",
                table: "DriverCharges");
        }
    }
}
