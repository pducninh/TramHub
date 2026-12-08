using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EVStation.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class GiaiDoan4Zalo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "DaNhacHetHan",
                table: "Redemptions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "CustomerOtps",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    MaHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    TaoLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    HetHan = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SoLanSai = table.Column<int>(type: "int", nullable: false),
                    DungLuc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerOtps", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ScheduledJobRuns",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Khoa = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                    Ngay = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ChayLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    KetQua = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScheduledJobRuns", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ZaloInbounds",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ZaloOaId = table.Column<int>(type: "int", nullable: false),
                    SuKien = table.Column<string>(type: "varchar(60)", unicode: false, maxLength: 60, nullable: false),
                    ZaloUserId = table.Column<string>(type: "varchar(50)", unicode: false, maxLength: 50, nullable: true),
                    MsgId = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: true),
                    NoiDungJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    NhanLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    XuLyLuc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SoLanThu = table.Column<int>(type: "int", nullable: false),
                    Loi = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ZaloInbounds", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ZaloLinkCodes",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Ma = table.Column<string>(type: "varchar(10)", unicode: false, maxLength: 10, nullable: false),
                    CustomerId = table.Column<int>(type: "int", nullable: true),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    TaoLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    HetHan = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DungLuc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ZaloLinkCodes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ZaloOas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: true),
                    Ten = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    OaId = table.Column<string>(type: "varchar(50)", unicode: false, maxLength: 50, nullable: false),
                    AppId = table.Column<string>(type: "varchar(50)", unicode: false, maxLength: 50, nullable: false),
                    AppSecretMaHoa = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    OaSecretMaHoa = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    AccessTokenMaHoa = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    RefreshTokenMaHoa = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    TokenHetHan = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DangBat = table.Column<bool>(type: "bit", nullable: false),
                    BaoCaoCuoiNgay = table.Column<bool>(type: "bit", nullable: false),
                    NhacNhapExcel = table.Column<bool>(type: "bit", nullable: false),
                    LanNhanCuoi = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LanGuiCuoi = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LoiCuoi = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    LanLoiCuoi = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NgayTao = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ZaloOas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ZaloOas_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ZaloOutbounds",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DoiTuong = table.Column<int>(type: "int", nullable: false),
                    TenantId = table.Column<int>(type: "int", nullable: true),
                    CustomerId = table.Column<int>(type: "int", nullable: true),
                    ZaloOaId = table.Column<int>(type: "int", nullable: true),
                    ZaloUserId = table.Column<string>(type: "varchar(50)", unicode: false, maxLength: 50, nullable: true),
                    Loai = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    NoiDung = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    TrangThai = table.Column<int>(type: "int", nullable: false),
                    Loi = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    SoLanThu = table.Column<int>(type: "int", nullable: false),
                    TaoLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    GuiLuc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ZaloOutbounds", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ZaloFollowers",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ZaloOaId = table.Column<int>(type: "int", nullable: false),
                    ZaloUserId = table.Column<string>(type: "varchar(50)", unicode: false, maxLength: 50, nullable: false),
                    TenHienThi = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    CustomerId = table.Column<int>(type: "int", nullable: true),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    LienKetLuc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    TuongTacCuoi = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DangQuanTam = table.Column<bool>(type: "bit", nullable: false),
                    TrangThai = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    DuLieuTam = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    TrangThaiHetHan = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SoDienThoaiTam = table.Column<string>(type: "varchar(15)", unicode: false, maxLength: 15, nullable: true),
                    NgayTao = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ZaloFollowers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ZaloFollowers_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ZaloFollowers_ZaloOas_ZaloOaId",
                        column: x => x.ZaloOaId,
                        principalTable: "ZaloOas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerOtps_CustomerId_TaoLuc",
                table: "CustomerOtps",
                columns: new[] { "CustomerId", "TaoLuc" });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduledJobRuns_Khoa_Ngay",
                table: "ScheduledJobRuns",
                columns: new[] { "Khoa", "Ngay" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ZaloFollowers_CustomerId",
                table: "ZaloFollowers",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_ZaloFollowers_UserId",
                table: "ZaloFollowers",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_ZaloFollowers_ZaloOaId_ZaloUserId",
                table: "ZaloFollowers",
                columns: new[] { "ZaloOaId", "ZaloUserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ZaloInbounds_XuLyLuc_Id",
                table: "ZaloInbounds",
                columns: new[] { "XuLyLuc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ZaloInbounds_ZaloOaId_MsgId",
                table: "ZaloInbounds",
                columns: new[] { "ZaloOaId", "MsgId" },
                unique: true,
                filter: "[MsgId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ZaloLinkCodes_Ma",
                table: "ZaloLinkCodes",
                column: "Ma");

            migrationBuilder.CreateIndex(
                name: "IX_ZaloOas_AppId",
                table: "ZaloOas",
                column: "AppId");

            migrationBuilder.CreateIndex(
                name: "IX_ZaloOas_OaId",
                table: "ZaloOas",
                column: "OaId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ZaloOas_TenantId",
                table: "ZaloOas",
                column: "TenantId",
                unique: true,
                filter: "[TenantId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ZaloOutbounds_TrangThai_TaoLuc",
                table: "ZaloOutbounds",
                columns: new[] { "TrangThai", "TaoLuc" });

            migrationBuilder.CreateIndex(
                name: "IX_ZaloOutbounds_ZaloOaId_TaoLuc",
                table: "ZaloOutbounds",
                columns: new[] { "ZaloOaId", "TaoLuc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CustomerOtps");

            migrationBuilder.DropTable(
                name: "ScheduledJobRuns");

            migrationBuilder.DropTable(
                name: "ZaloFollowers");

            migrationBuilder.DropTable(
                name: "ZaloInbounds");

            migrationBuilder.DropTable(
                name: "ZaloLinkCodes");

            migrationBuilder.DropTable(
                name: "ZaloOutbounds");

            migrationBuilder.DropTable(
                name: "ZaloOas");

            migrationBuilder.DropColumn(
                name: "DaNhacHetHan",
                table: "Redemptions");
        }
    }
}
