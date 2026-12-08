using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EVStation.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AnhTram : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "StationPhotos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    StationId = table.Column<int>(type: "int", nullable: false),
                    TenTep = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    ChuThich = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    ThuTu = table.Column<int>(type: "int", nullable: false),
                    LaAnhBia = table.Column<bool>(type: "bit", nullable: false),
                    Rong = table.Column<int>(type: "int", nullable: false),
                    Cao = table.Column<int>(type: "int", nullable: false),
                    KichThuoc = table.Column<long>(type: "bigint", nullable: false),
                    NgayTao = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StationPhotos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StationPhotos_Stations_StationId",
                        column: x => x.StationId,
                        principalTable: "Stations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StationPhotos_StationId_ThuTu",
                table: "StationPhotos",
                columns: new[] { "StationId", "ThuTu" });

            migrationBuilder.CreateIndex(
                name: "IX_StationPhotos_TenTep",
                table: "StationPhotos",
                column: "TenTep",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StationPhotos");
        }
    }
}
