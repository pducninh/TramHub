using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EVStation.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class GiaiDoan5ViDungChung : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "EnableCarWashIoT",
                table: "Tenants",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "EnableLoyalty",
                table: "Tenants",
                type: "bit",
                nullable: false,
                defaultValue: true); // chủ đầu tư hiện có giữ nguyên tích điểm

            migrationBuilder.AddColumn<bool>(
                name: "EnablePos",
                table: "Tenants",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceId",
                table: "PointLedgers",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SourceModule",
                table: "PointLedgers",
                type: "int",
                nullable: false,
                defaultValue: 1); // Loyalty

            // Gắn nguồn cho bút toán cũ: đổi quà / hoàn mã → PartnerRedeem (mã đổi quà); cộng từ phiếu → mã phiên sạc.
            migrationBuilder.Sql("UPDATE [PointLedgers] SET [SourceModule] = 4, [ReferenceId] = CAST([RedemptionId] AS nvarchar(64)) WHERE [RedemptionId] IS NOT NULL;");
            migrationBuilder.Sql("UPDATE l SET [ReferenceId] = c.[MaPhien] FROM [PointLedgers] l JOIN [PointClaims] c ON c.[Id] = l.[ClaimId] WHERE l.[ClaimId] IS NOT NULL AND l.[RedemptionId] IS NULL;");

            migrationBuilder.CreateTable(
                name: "PointHolds",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    SoDiem = table.Column<int>(type: "int", nullable: false),
                    SourceModule = table.Column<int>(type: "int", nullable: false),
                    ReferenceId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    TrangThai = table.Column<int>(type: "int", nullable: false),
                    TaoLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    HetHanLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    XuLyLuc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LedgerId = table.Column<long>(type: "bigint", nullable: true),
                    GhiChu = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PointHolds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PointHolds_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PointLedgers_SourceModule_ReferenceId",
                table: "PointLedgers",
                columns: new[] { "SourceModule", "ReferenceId" });

            migrationBuilder.CreateIndex(
                name: "IX_PointHolds_CustomerId_TenantId_TrangThai",
                table: "PointHolds",
                columns: new[] { "CustomerId", "TenantId", "TrangThai" });

            migrationBuilder.CreateIndex(
                name: "IX_PointHolds_SourceModule_ReferenceId",
                table: "PointHolds",
                columns: new[] { "SourceModule", "ReferenceId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PointHolds");

            migrationBuilder.DropIndex(
                name: "IX_PointLedgers_SourceModule_ReferenceId",
                table: "PointLedgers");

            migrationBuilder.DropColumn(
                name: "EnableCarWashIoT",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "EnableLoyalty",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "EnablePos",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "PointLedgers");

            migrationBuilder.DropColumn(
                name: "SourceModule",
                table: "PointLedgers");
        }
    }
}
