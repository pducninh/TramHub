using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ChotCaSoChiQuan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CashHandovers_TenantId_TrangThai_TaoLuc",
                table: "CashHandovers");

            migrationBuilder.AddColumn<DateTime>(
                name: "ChotCaTu",
                table: "PosShops",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "QuanId",
                table: "CashHandovers",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PosShopExpenses",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    ShopId = table.Column<int>(type: "int", nullable: false),
                    Ngay = table.Column<DateTime>(type: "date", nullable: false),
                    Loai = table.Column<int>(type: "int", nullable: false),
                    SoTien = table.Column<decimal>(type: "decimal(14,0)", precision: 14, scale: 0, nullable: false),
                    GhiChu = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    TuTienBan = table.Column<bool>(type: "bit", nullable: false),
                    NguoiTaoId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    NguoiTao = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    TaoLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ChotCaId = table.Column<long>(type: "bigint", nullable: true),
                    XoaLuc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NguoiXoa = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PosShopExpenses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PosShopExpenses_PosShops_ShopId",
                        column: x => x.ShopId,
                        principalTable: "PosShops",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            // Quán đối tác đang có: chốt ca chỉ tính tiền thu từ lúc nâng cấp, không dồn hóa đơn cũ.
            // EXEC vì cột vừa thêm trong cùng lô lệnh.
            migrationBuilder.Sql("EXEC(N'UPDATE [PosShops] SET [ChotCaTu] = GETDATE() WHERE [LaCuaChuTram] = 0')");

            migrationBuilder.CreateIndex(
                name: "IX_CashHandovers_TenantId_QuanId_TrangThai_TaoLuc",
                table: "CashHandovers",
                columns: new[] { "TenantId", "QuanId", "TrangThai", "TaoLuc" });

            migrationBuilder.CreateIndex(
                name: "IX_PosShopExpenses_ShopId",
                table: "PosShopExpenses",
                column: "ShopId");

            migrationBuilder.CreateIndex(
                name: "IX_PosShopExpenses_TenantId_ShopId_Ngay",
                table: "PosShopExpenses",
                columns: new[] { "TenantId", "ShopId", "Ngay" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PosShopExpenses");

            migrationBuilder.DropIndex(
                name: "IX_CashHandovers_TenantId_QuanId_TrangThai_TaoLuc",
                table: "CashHandovers");

            migrationBuilder.DropColumn(
                name: "ChotCaTu",
                table: "PosShops");

            migrationBuilder.DropColumn(
                name: "QuanId",
                table: "CashHandovers");

            migrationBuilder.CreateIndex(
                name: "IX_CashHandovers_TenantId_TrangThai_TaoLuc",
                table: "CashHandovers",
                columns: new[] { "TenantId", "TrangThai", "TaoLuc" });
        }
    }
}
