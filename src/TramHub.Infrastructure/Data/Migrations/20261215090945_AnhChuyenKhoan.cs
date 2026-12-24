using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AnhChuyenKhoan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "TamKichHoatDen",
                table: "Tenants",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PaymentProofs",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    InvoiceId = table.Column<long>(type: "bigint", nullable: false),
                    AnhPath = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    AnhSha256 = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    SoTienDoc = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: true),
                    NoiDungDoc = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    SoTaiKhoanDoc = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    MaGiaoDichDoc = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    AiNhaCungCap = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    KetQuaKiem = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    TrangThai = table.Column<int>(type: "int", nullable: false),
                    TamKichHoatDen = table.Column<DateTime>(type: "date", nullable: true),
                    LaGianLan = table.Column<bool>(type: "bit", nullable: false),
                    GuiLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NguoiGui = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    XuLyLuc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NguoiXuLy = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    LyDo = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentProofs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PaymentProofs_Invoices_InvoiceId",
                        column: x => x.InvoiceId,
                        principalTable: "Invoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentProofs_AnhSha256",
                table: "PaymentProofs",
                column: "AnhSha256",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentProofs_InvoiceId",
                table: "PaymentProofs",
                column: "InvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentProofs_TenantId_TrangThai",
                table: "PaymentProofs",
                columns: new[] { "TenantId", "TrangThai" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PaymentProofs");

            migrationBuilder.DropColumn(
                name: "TamKichHoatDen",
                table: "Tenants");
        }
    }
}
