using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ThuTienVaIn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BankAccountName",
                table: "PosShops",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BankAccountNo",
                table: "PosShops",
                type: "varchar(32)",
                unicode: false,
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BankBin",
                table: "PosShops",
                type: "varchar(6)",
                unicode: false,
                maxLength: 6,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ChanHoaDon",
                table: "PosShops",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "InPhieuBep",
                table: "PosShops",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "KhoGiayMm",
                table: "PosShops",
                type: "int",
                nullable: false,
                defaultValue: 80);

            migrationBuilder.AddColumn<bool>(
                name: "TuInHoaDon",
                table: "PosShops",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "BankAccountName",
                table: "PosSettings",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BankAccountNo",
                table: "PosSettings",
                type: "varchar(32)",
                unicode: false,
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BankBin",
                table: "PosSettings",
                type: "varchar(6)",
                unicode: false,
                maxLength: 6,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ChanHoaDon",
                table: "PosSettings",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "InPhieuBep",
                table: "PosSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "KhoGiayMm",
                table: "PosSettings",
                type: "int",
                nullable: false,
                defaultValue: 80);

            migrationBuilder.AddColumn<bool>(
                name: "TuInHoaDon",
                table: "PosSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "DaInBepLuc",
                table: "PosOrders",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BankAccountName",
                table: "PosShops");

            migrationBuilder.DropColumn(
                name: "BankAccountNo",
                table: "PosShops");

            migrationBuilder.DropColumn(
                name: "BankBin",
                table: "PosShops");

            migrationBuilder.DropColumn(
                name: "ChanHoaDon",
                table: "PosShops");

            migrationBuilder.DropColumn(
                name: "InPhieuBep",
                table: "PosShops");

            migrationBuilder.DropColumn(
                name: "KhoGiayMm",
                table: "PosShops");

            migrationBuilder.DropColumn(
                name: "TuInHoaDon",
                table: "PosShops");

            migrationBuilder.DropColumn(
                name: "BankAccountName",
                table: "PosSettings");

            migrationBuilder.DropColumn(
                name: "BankAccountNo",
                table: "PosSettings");

            migrationBuilder.DropColumn(
                name: "BankBin",
                table: "PosSettings");

            migrationBuilder.DropColumn(
                name: "ChanHoaDon",
                table: "PosSettings");

            migrationBuilder.DropColumn(
                name: "InPhieuBep",
                table: "PosSettings");

            migrationBuilder.DropColumn(
                name: "KhoGiayMm",
                table: "PosSettings");

            migrationBuilder.DropColumn(
                name: "TuInHoaDon",
                table: "PosSettings");

            migrationBuilder.DropColumn(
                name: "DaInBepLuc",
                table: "PosOrders");
        }
    }
}
