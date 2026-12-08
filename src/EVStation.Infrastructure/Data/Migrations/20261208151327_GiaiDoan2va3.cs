using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EVStation.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class GiaiDoan2va3 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AiKeys",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    NhaCungCap = table.Column<int>(type: "int", nullable: false),
                    Ten = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Model = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    KhoaMaHoa = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    DuoiKhoa = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: true),
                    DangBat = table.Column<bool>(type: "bit", nullable: false),
                    UuTien = table.Column<int>(type: "int", nullable: false),
                    SoLanGoi = table.Column<int>(type: "int", nullable: false),
                    SoLanLoi = table.Column<int>(type: "int", nullable: false),
                    LanGoiCuoi = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LanLoiCuoi = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LoiCuoi = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    NgayTao = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AiKeys", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Customers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SoDienThoai = table.Column<string>(type: "varchar(15)", unicode: false, maxLength: 15, nullable: false),
                    HoTen = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    BienSo = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    MatKhauHash = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    KichHoatLuc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    KichHoatTokenHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    KichHoatHetHan = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SoLanSaiMatKhau = table.Column<int>(type: "int", nullable: false),
                    KhoaDen = table.Column<DateTime>(type: "datetime2", nullable: true),
                    BaoMatStamp = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    DangHoatDong = table.Column<bool>(type: "bit", nullable: false),
                    NgayTao = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Customers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Rewards",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    Ten = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    MoTa = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    SoDiem = table.Column<int>(type: "int", nullable: false),
                    SoLuongCon = table.Column<int>(type: "int", nullable: true),
                    SoNgayHieuLuc = table.Column<int>(type: "int", nullable: false),
                    DangMo = table.Column<bool>(type: "bit", nullable: false),
                    ThuTu = table.Column<int>(type: "int", nullable: false),
                    NgayTao = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Rewards", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PointClaims",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    StationId = table.Column<int>(type: "int", nullable: false),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    MaPhien = table.Column<string>(type: "char(24)", unicode: false, fixedLength: true, maxLength: 24, nullable: false),
                    AnhPath = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    AnhSha256 = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    AiNhaCungCap = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    AiModel = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    AiJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    AnhBatDau = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AnhKetThuc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AnhKwh = table.Column<decimal>(type: "decimal(10,3)", precision: 10, scale: 3, nullable: true),
                    AnhTongTien = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: true),
                    AnhDiaChi = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    KhachSuaTay = table.Column<bool>(type: "bit", nullable: false),
                    BatDauTheoMa = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TrangThai = table.Column<int>(type: "int", nullable: false),
                    GhiChu = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    SessionId = table.Column<long>(type: "bigint", nullable: true),
                    DiemDuKien = table.Column<int>(type: "int", nullable: false),
                    DiemCong = table.Column<int>(type: "int", nullable: true),
                    NgayGui = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NgayXuLy = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NguoiXuLyId = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    NguoiXuLyTen = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PointClaims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PointClaims_ChargingSessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "ChargingSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PointClaims_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PointClaims_Stations_StationId",
                        column: x => x.StationId,
                        principalTable: "Stations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PointLedgers",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    Loai = table.Column<int>(type: "int", nullable: false),
                    SoDiem = table.Column<int>(type: "int", nullable: false),
                    ClaimId = table.Column<long>(type: "bigint", nullable: true),
                    RedemptionId = table.Column<long>(type: "bigint", nullable: true),
                    HetHanLuc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    GhiChu = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    NguoiTaoId = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    NguoiTaoTen = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    ThoiGian = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PointLedgers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PointLedgers_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Redemptions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    RewardId = table.Column<int>(type: "int", nullable: false),
                    TenQua = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    SoDiem = table.Column<int>(type: "int", nullable: false),
                    MaKhuyenMai = table.Column<string>(type: "char(8)", unicode: false, fixedLength: true, maxLength: 8, nullable: false),
                    NgayDoi = table.Column<DateTime>(type: "datetime2", nullable: false),
                    HetHan = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TrangThai = table.Column<int>(type: "int", nullable: false),
                    DungLuc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    StationIdDung = table.Column<int>(type: "int", nullable: true),
                    NhanVienXacNhanId = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    NhanVienXacNhanTen = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    PhienBan = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Redemptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Redemptions_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Redemptions_Rewards_RewardId",
                        column: x => x.RewardId,
                        principalTable: "Rewards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Customers_SoDienThoai",
                table: "Customers",
                column: "SoDienThoai",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PointClaims_AnhSha256",
                table: "PointClaims",
                column: "AnhSha256");

            migrationBuilder.CreateIndex(
                name: "IX_PointClaims_CustomerId_NgayGui",
                table: "PointClaims",
                columns: new[] { "CustomerId", "NgayGui" });

            migrationBuilder.CreateIndex(
                name: "IX_PointClaims_MaPhien",
                table: "PointClaims",
                column: "MaPhien",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PointClaims_SessionId",
                table: "PointClaims",
                column: "SessionId");

            migrationBuilder.CreateIndex(
                name: "IX_PointClaims_StationId",
                table: "PointClaims",
                column: "StationId");

            migrationBuilder.CreateIndex(
                name: "IX_PointClaims_TenantId_TrangThai_NgayGui",
                table: "PointClaims",
                columns: new[] { "TenantId", "TrangThai", "NgayGui" });

            migrationBuilder.CreateIndex(
                name: "IX_PointLedgers_ClaimId",
                table: "PointLedgers",
                column: "ClaimId",
                unique: true,
                filter: "[ClaimId] IS NOT NULL AND [Loai] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_PointLedgers_CustomerId_TenantId",
                table: "PointLedgers",
                columns: new[] { "CustomerId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_Redemptions_CustomerId_TrangThai",
                table: "Redemptions",
                columns: new[] { "CustomerId", "TrangThai" });

            migrationBuilder.CreateIndex(
                name: "IX_Redemptions_MaKhuyenMai",
                table: "Redemptions",
                column: "MaKhuyenMai",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Redemptions_RewardId",
                table: "Redemptions",
                column: "RewardId");

            migrationBuilder.CreateIndex(
                name: "IX_Redemptions_TenantId_NgayDoi",
                table: "Redemptions",
                columns: new[] { "TenantId", "NgayDoi" });

            migrationBuilder.CreateIndex(
                name: "IX_Rewards_TenantId",
                table: "Rewards",
                column: "TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AiKeys");

            migrationBuilder.DropTable(
                name: "PointClaims");

            migrationBuilder.DropTable(
                name: "PointLedgers");

            migrationBuilder.DropTable(
                name: "Redemptions");

            migrationBuilder.DropTable(
                name: "Customers");

            migrationBuilder.DropTable(
                name: "Rewards");
        }
    }
}
