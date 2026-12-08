using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EVStation.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class KhoiTao : Migration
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
                name: "AspNetRoles",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    NormalizedName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetRoles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AuditLogs",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: true),
                    UserId = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UserName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    HanhDong = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ChiTiet = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ThoiGian = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuditLogs", x => x.Id);
                });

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
                name: "ImportBatches",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    TenFile = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
                    Sha256 = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    SoDong = table.Column<int>(type: "int", nullable: false),
                    SoMoi = table.Column<int>(type: "int", nullable: false),
                    SoTrung = table.Column<int>(type: "int", nullable: false),
                    SoLoi = table.Column<int>(type: "int", nullable: false),
                    TongKwhMoi = table.Column<decimal>(type: "decimal(14,3)", precision: 14, scale: 3, nullable: false),
                    TuNgay = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DenNgay = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ChiTiet = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    NguoiNhapId = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    NguoiNhapTen = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    ThoiGian = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImportBatches", x => x.Id);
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
                name: "Tenants",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Ten = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    NguoiLienHe = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    SoDienThoai = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Email = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    DiaChi = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    DangHoatDong = table.Column<bool>(type: "bit", nullable: false),
                    NgayTao = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EnableLoyalty = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    EnablePos = table.Column<bool>(type: "bit", nullable: false),
                    EnableCarWashIoT = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tenants", x => x.Id);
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
                name: "AspNetRoleClaims",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RoleId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    ClaimType = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ClaimValue = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetRoleClaims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AspNetRoleClaims_AspNetRoles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "AspNetRoles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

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
                    ReferenceId = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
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
                    SourceModule = table.Column<int>(type: "int", nullable: false),
                    ReferenceId = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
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
                    DaNhacHetHan = table.Column<bool>(type: "bit", nullable: false),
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

            migrationBuilder.CreateTable(
                name: "AspNetUsers",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    HoTen = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    TenantId = table.Column<int>(type: "int", nullable: true),
                    DangHoatDong = table.Column<bool>(type: "bit", nullable: false),
                    NgayTao = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UserName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    NormalizedUserName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    NormalizedEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    EmailConfirmed = table.Column<bool>(type: "bit", nullable: false),
                    PasswordHash = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    SecurityStamp = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PhoneNumber = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PhoneNumberConfirmed = table.Column<bool>(type: "bit", nullable: false),
                    TwoFactorEnabled = table.Column<bool>(type: "bit", nullable: false),
                    LockoutEnd = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LockoutEnabled = table.Column<bool>(type: "bit", nullable: false),
                    AccessFailedCount = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUsers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AspNetUsers_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Stations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    MaTram = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    TenTram = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    DiaChi = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    TenNhanDien = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    DonGiaKwh = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: true),
                    DangHoatDong = table.Column<bool>(type: "bit", nullable: false),
                    NgayTao = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Stations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Stations_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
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
                name: "AspNetUserClaims",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    ClaimType = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ClaimValue = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserClaims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AspNetUserClaims_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserLogins",
                columns: table => new
                {
                    LoginProvider = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    ProviderKey = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    ProviderDisplayName = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserLogins", x => new { x.LoginProvider, x.ProviderKey });
                    table.ForeignKey(
                        name: "FK_AspNetUserLogins_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserRoles",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    RoleId = table.Column<string>(type: "nvarchar(450)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserRoles", x => new { x.UserId, x.RoleId });
                    table.ForeignKey(
                        name: "FK_AspNetUserRoles_AspNetRoles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "AspNetRoles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AspNetUserRoles_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserTokens",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    LoginProvider = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Value = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserTokens", x => new { x.UserId, x.LoginProvider, x.Name });
                    table.ForeignKey(
                        name: "FK_AspNetUserTokens_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Chargers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    StationId = table.Column<int>(type: "int", nullable: false),
                    Model = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    NgayTao = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Chargers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Chargers_Stations_StationId",
                        column: x => x.StationId,
                        principalTable: "Stations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ChargingSessions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    StationId = table.Column<int>(type: "int", nullable: false),
                    MaPhien = table.Column<string>(type: "char(24)", unicode: false, fixedLength: true, maxLength: 24, nullable: false),
                    Loai = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Model = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    BatDau = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Dung = table.Column<DateTime>(type: "datetime2", nullable: true),
                    KetThuc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Kwh = table.Column<decimal>(type: "decimal(10,3)", precision: 10, scale: 3, nullable: false),
                    TongTien = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: true),
                    MaPhienKhopGio = table.Column<bool>(type: "bit", nullable: false),
                    ImportBatchId = table.Column<int>(type: "int", nullable: false),
                    NgayNhap = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChargingSessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ChargingSessions_ImportBatches_ImportBatchId",
                        column: x => x.ImportBatchId,
                        principalTable: "ImportBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChargingSessions_Stations_StationId",
                        column: x => x.StationId,
                        principalTable: "Stations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StaffStations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    StationId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StaffStations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StaffStations_Stations_StationId",
                        column: x => x.StationId,
                        principalTable: "Stations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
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

            migrationBuilder.CreateIndex(
                name: "IX_AspNetRoleClaims_RoleId",
                table: "AspNetRoleClaims",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "RoleNameIndex",
                table: "AspNetRoles",
                column: "NormalizedName",
                unique: true,
                filter: "[NormalizedName] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserClaims_UserId",
                table: "AspNetUserClaims",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserLogins_UserId",
                table: "AspNetUserLogins",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserRoles_RoleId",
                table: "AspNetUserRoles",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "EmailIndex",
                table: "AspNetUsers",
                column: "NormalizedEmail");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUsers_TenantId",
                table: "AspNetUsers",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "UserNameIndex",
                table: "AspNetUsers",
                column: "NormalizedUserName",
                unique: true,
                filter: "[NormalizedUserName] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_TenantId_ThoiGian",
                table: "AuditLogs",
                columns: new[] { "TenantId", "ThoiGian" });

            migrationBuilder.CreateIndex(
                name: "IX_Chargers_StationId_Model",
                table: "Chargers",
                columns: new[] { "StationId", "Model" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChargingSessions_ImportBatchId",
                table: "ChargingSessions",
                column: "ImportBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_ChargingSessions_MaPhien",
                table: "ChargingSessions",
                column: "MaPhien",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChargingSessions_StationId_BatDau",
                table: "ChargingSessions",
                columns: new[] { "StationId", "BatDau" });

            migrationBuilder.CreateIndex(
                name: "IX_ChargingSessions_TenantId_BatDau",
                table: "ChargingSessions",
                columns: new[] { "TenantId", "BatDau" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerOtps_CustomerId_TaoLuc",
                table: "CustomerOtps",
                columns: new[] { "CustomerId", "TaoLuc" });

            migrationBuilder.CreateIndex(
                name: "IX_Customers_SoDienThoai",
                table: "Customers",
                column: "SoDienThoai",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ImportBatches_TenantId_ThoiGian",
                table: "ImportBatches",
                columns: new[] { "TenantId", "ThoiGian" });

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
                name: "IX_PointHolds_CustomerId_TenantId_TrangThai",
                table: "PointHolds",
                columns: new[] { "CustomerId", "TenantId", "TrangThai" });

            migrationBuilder.CreateIndex(
                name: "IX_PointHolds_SourceModule_ReferenceId",
                table: "PointHolds",
                columns: new[] { "SourceModule", "ReferenceId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PointLedgers_CustomerId_TenantId",
                table: "PointLedgers",
                columns: new[] { "CustomerId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_PointLedgers_SourceModule_ReferenceId_Loai",
                table: "PointLedgers",
                columns: new[] { "SourceModule", "ReferenceId", "Loai" },
                unique: true);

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

            migrationBuilder.CreateIndex(
                name: "IX_ScheduledJobRuns_Khoa_Ngay",
                table: "ScheduledJobRuns",
                columns: new[] { "Khoa", "Ngay" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StaffStations_StationId",
                table: "StaffStations",
                column: "StationId");

            migrationBuilder.CreateIndex(
                name: "IX_StaffStations_UserId_StationId",
                table: "StaffStations",
                columns: new[] { "UserId", "StationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Stations_MaTram",
                table: "Stations",
                column: "MaTram",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Stations_TenantId",
                table: "Stations",
                column: "TenantId");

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
                name: "AiKeys");

            migrationBuilder.DropTable(
                name: "AspNetRoleClaims");

            migrationBuilder.DropTable(
                name: "AspNetUserClaims");

            migrationBuilder.DropTable(
                name: "AspNetUserLogins");

            migrationBuilder.DropTable(
                name: "AspNetUserRoles");

            migrationBuilder.DropTable(
                name: "AspNetUserTokens");

            migrationBuilder.DropTable(
                name: "AuditLogs");

            migrationBuilder.DropTable(
                name: "Chargers");

            migrationBuilder.DropTable(
                name: "CustomerOtps");

            migrationBuilder.DropTable(
                name: "PointClaims");

            migrationBuilder.DropTable(
                name: "PointHolds");

            migrationBuilder.DropTable(
                name: "PointLedgers");

            migrationBuilder.DropTable(
                name: "Redemptions");

            migrationBuilder.DropTable(
                name: "ScheduledJobRuns");

            migrationBuilder.DropTable(
                name: "StaffStations");

            migrationBuilder.DropTable(
                name: "ZaloFollowers");

            migrationBuilder.DropTable(
                name: "ZaloInbounds");

            migrationBuilder.DropTable(
                name: "ZaloLinkCodes");

            migrationBuilder.DropTable(
                name: "ZaloOutbounds");

            migrationBuilder.DropTable(
                name: "AspNetRoles");

            migrationBuilder.DropTable(
                name: "AspNetUsers");

            migrationBuilder.DropTable(
                name: "ChargingSessions");

            migrationBuilder.DropTable(
                name: "Rewards");

            migrationBuilder.DropTable(
                name: "Customers");

            migrationBuilder.DropTable(
                name: "ZaloOas");

            migrationBuilder.DropTable(
                name: "ImportBatches");

            migrationBuilder.DropTable(
                name: "Stations");

            migrationBuilder.DropTable(
                name: "Tenants");
        }
    }
}
