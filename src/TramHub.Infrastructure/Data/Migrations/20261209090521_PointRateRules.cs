using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TramHub.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class PointRateRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PointRateRules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    StationId = table.Column<int>(type: "int", nullable: true),
                    Ten = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    TuGio = table.Column<TimeSpan>(type: "time", nullable: false),
                    DenGio = table.Column<TimeSpan>(type: "time", nullable: false),
                    DiemMoiKwh = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: false),
                    UuTien = table.Column<int>(type: "int", nullable: false),
                    DangBat = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PointRateRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PointRateRules_Stations_StationId",
                        column: x => x.StationId,
                        principalTable: "Stations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PointRateRules_StationId",
                table: "PointRateRules",
                column: "StationId");

            migrationBuilder.CreateIndex(
                name: "IX_PointRateRules_TenantId_StationId_UuTien",
                table: "PointRateRules",
                columns: new[] { "TenantId", "StationId", "UuTien" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PointRateRules");
        }
    }
}
