using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ChienDichZalo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ZaloCampaigns",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    DoiTuong = table.Column<int>(type: "int", nullable: false),
                    NoiDung = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    KemLinkDoiQua = table.Column<bool>(type: "bit", nullable: false),
                    SoNguoiNhan = table.Column<int>(type: "int", nullable: false),
                    SoQuaHan = table.Column<int>(type: "int", nullable: false),
                    TaoLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NguoiTao = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ZaloCampaigns", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ZaloCampaigns_TenantId_TaoLuc",
                table: "ZaloCampaigns",
                columns: new[] { "TenantId", "TaoLuc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ZaloCampaigns");
        }
    }
}
