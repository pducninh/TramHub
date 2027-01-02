using TramHub.Core.Shared;
using TramHub.Core.Shared.Fleet;
using TramHub.Core.Shared.Wallet;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace TramHub.Infrastructure.Shared;

/// <summary>
/// Cấu hình bảng của nền tảng dùng chung (chủ đầu tư, trạm, khách, ví điểm, khóa AI, nhật ký).
/// Bộ lọc theo chủ đầu tư KHÔNG khai báo ở đây — AppDbContext tự gắn cho mọi <see cref="ITenantOwned"/>.
/// </summary>
internal sealed class SharedModel :
    IEntityTypeConfiguration<Tenant>,
    IEntityTypeConfiguration<Station>,
    IEntityTypeConfiguration<StationPhoto>,
    IEntityTypeConfiguration<StaffStation>,
    IEntityTypeConfiguration<AuditLog>,
    IEntityTypeConfiguration<ScheduledJobRun>,
    IEntityTypeConfiguration<Customer>,
    IEntityTypeConfiguration<CustomerOtp>,
    IEntityTypeConfiguration<AiKey>,
    IEntityTypeConfiguration<AiImageUsage>,
    IEntityTypeConfiguration<PointLedger>,
    IEntityTypeConfiguration<PointHold>,
    IEntityTypeConfiguration<CustomerVehicle>,
    IEntityTypeConfiguration<FleetCompany>,
    IEntityTypeConfiguration<FleetVehicle>,
    IEntityTypeConfiguration<FleetDriver>
{
    public void Configure(EntityTypeBuilder<Tenant> e)
    {
        e.Property(x => x.GiaiThuongXepHang).HasMaxLength(200);
        e.Property(x => x.Ten).HasMaxLength(200).IsRequired();
        e.Property(x => x.Slug).HasMaxLength(80).IsUnicode(false);
        e.HasIndex(x => x.Slug).IsUnique().HasFilter("[Slug] IS NOT NULL");
        e.Property(x => x.ZaloOaUrl).HasMaxLength(300).IsUnicode(false);
        e.Property(x => x.MauThuongHieu).HasMaxLength(7).IsUnicode(false);
        e.Property(x => x.NguoiLienHe).HasMaxLength(150);
        e.Property(x => x.SoDienThoai).HasMaxLength(20);
        e.Property(x => x.Email).HasMaxLength(150);
        e.Property(x => x.DiaChi).HasMaxLength(300);
        // Cột mặc định trong CSDL: chủ đầu tư thêm bằng SQL tay vẫn có tích điểm.
        e.Property(x => x.EnableLoyalty).HasDefaultValue(true).HasSentinel(true);

        // Gói dịch vụ: hạn là NGÀY (trọn ngày), lọc tạm ngưng bằng SQL nên cần chỉ mục.
        e.Property(x => x.HetHan).HasColumnType("date");
        e.HasIndex(x => x.HetHan);
        e.Property(x => x.TamKichHoatDen).HasColumnType("date");
        e.HasOne(x => x.Plan).WithMany().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
        e.Property(x => x.HoaDonTenDonVi).HasMaxLength(200);
        e.Property(x => x.HoaDonMaSoThue).HasMaxLength(20).IsUnicode(false);
        e.Property(x => x.HoaDonDiaChi).HasMaxLength(300);
        e.Property(x => x.HoaDonEmail).HasMaxLength(150);
    }

    public void Configure(EntityTypeBuilder<Station> e)
    {
        e.Property(x => x.MaTram).HasMaxLength(50).IsRequired();
        e.HasIndex(x => x.MaTram).IsUnique();
        e.Property(x => x.TenTram).HasMaxLength(200).IsRequired();
        e.Property(x => x.DiaChi).HasMaxLength(300);
        e.Property(x => x.TenNhanDien).HasMaxLength(1000);
        e.Property(x => x.DonGiaKwh).HasPrecision(12, 2);
        e.Property(x => x.TinhThanh).HasMaxLength(50);
        e.Property(x => x.GioMoCua).HasMaxLength(100);
        e.Property(x => x.SoDienThoai).HasMaxLength(20).IsUnicode(false);
        e.Property(x => x.ZaloOaUrl).HasMaxLength(300).IsUnicode(false);
        e.Property(x => x.MoTa).HasMaxLength(500);
        e.Property(x => x.TenWifi).HasMaxLength(StationWifi.MaxTen);
        e.Property(x => x.MatKhauWifi).HasMaxLength(StationWifi.MaxMatKhau);
        e.Property(x => x.HienThiCongKhai).HasDefaultValue(true).HasSentinel(true);
        e.Ignore(x => x.ViTri);
        e.HasIndex(x => x.TenantId);
        e.HasOne(x => x.Tenant).WithMany(t => t.Stations).HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<StationPhoto> e)
    {
        e.Property(x => x.TenTep).HasMaxLength(32).IsUnicode(false).IsRequired();
        e.HasIndex(x => x.TenTep).IsUnique();
        e.Property(x => x.ChuThich).HasMaxLength(150);
        e.HasIndex(x => new { x.StationId, x.ThuTu });
        e.HasOne(x => x.Station).WithMany(s => s.Anh).HasForeignKey(x => x.StationId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<StaffStation> e)
    {
        e.HasIndex(x => new { x.UserId, x.StationId }).IsUnique();
        e.HasOne(x => x.Station).WithMany().HasForeignKey(x => x.StationId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<AuditLog> e)
    {
        e.Property(x => x.HanhDong).HasMaxLength(100);
        e.Property(x => x.UserName).HasMaxLength(150);
        e.HasIndex(x => new { x.TenantId, x.ThoiGian });
    }

    public void Configure(EntityTypeBuilder<ScheduledJobRun> e)
    {
        e.Property(x => x.Khoa).HasMaxLength(100).IsUnicode(false).IsRequired();
        e.HasIndex(x => new { x.Khoa, x.Ngay }).IsUnique();
        e.Property(x => x.KetQua).HasMaxLength(500);
    }

    /// <summary>Khách hàng: toàn nền tảng (không lọc theo chủ đầu tư).</summary>
    public void Configure(EntityTypeBuilder<Customer> e)
    {
        e.Property(x => x.SoDienThoai).HasMaxLength(15).IsUnicode(false).IsRequired();
        e.HasIndex(x => x.SoDienThoai).IsUnique();
        e.Property(x => x.HoTen).HasMaxLength(150);
        e.Property(x => x.BienSo).HasMaxLength(20);
        e.Property(x => x.MatKhauHash).HasMaxLength(200);
        e.Property(x => x.KichHoatTokenHash).HasMaxLength(64).IsUnicode(false);
        e.Property(x => x.BaoMatStamp).HasMaxLength(32).IsUnicode(false);
        e.Property(x => x.AnXepHang).HasDefaultValue(false);
        e.Property(x => x.MaGioiThieu).HasMaxLength(10).IsUnicode(false);
        e.HasIndex(x => x.MaGioiThieu).IsUnique().HasFilter("[MaGioiThieu] IS NOT NULL");
        e.HasIndex(x => new { x.GioiThieuBoiId, x.ThuongGioiThieuLuc });
        e.Ignore(x => x.DaKichHoat);
    }

    public void Configure(EntityTypeBuilder<CustomerOtp> e)
    {
        e.Property(x => x.MaHash).HasMaxLength(64).IsUnicode(false);
        e.HasIndex(x => new { x.CustomerId, x.TaoLuc });
    }

    public void Configure(EntityTypeBuilder<AiKey> e)
    {
        e.Property(x => x.Ten).HasMaxLength(100).IsRequired();
        e.Property(x => x.Model).HasMaxLength(100).IsRequired();
        e.Property(x => x.ModelTaoAnh).HasMaxLength(100);
        e.Property(x => x.BaseUrl).HasMaxLength(300).IsUnicode(false);
        e.Property(x => x.KhoaMaHoa).HasMaxLength(2000).IsRequired();
        e.Property(x => x.DuoiKhoa).HasMaxLength(8);
        e.Property(x => x.LoiCuoi).HasMaxLength(500);
    }

    public void Configure(EntityTypeBuilder<AiImageUsage> e)
    {
        e.Property(x => x.Viec).HasMaxLength(120).IsRequired();
        e.HasIndex(x => new { x.TenantId, x.TaoLuc });
    }

    public void Configure(EntityTypeBuilder<PointLedger> e)
    {
        e.Property(x => x.GhiChu).HasMaxLength(500);
        e.Property(x => x.NguoiTaoTen).HasMaxLength(150);
        e.Property(x => x.ReferenceId).HasMaxLength(SourceModules.ReferenceMaxLength).IsUnicode(false).IsRequired();
        e.HasIndex(x => new { x.CustomerId, x.TenantId });
        // Lũy đẳng ở mức CSDL: mỗi nghiệp vụ chỉ cộng / trừ / hoàn một lần (VD một phiên sạc chỉ cộng điểm một lần,
        // một mã khuyến mãi chỉ trừ và hoàn một lần, một lượt rửa chỉ trừ một lần dù ESP32 gửi ACK lặp).
        e.HasIndex(x => new { x.SourceModule, x.ReferenceId, x.Loai }).IsUnique();
        e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<PointHold> e)
    {
        e.Property(x => x.ReferenceId).HasMaxLength(SourceModules.ReferenceMaxLength).IsUnicode(false).IsRequired();
        e.Property(x => x.GhiChu).HasMaxLength(500);
        e.HasIndex(x => new { x.SourceModule, x.ReferenceId }).IsUnique();
        e.HasIndex(x => new { x.CustomerId, x.TenantId, x.TrangThai });
        e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
    }

    /// <summary>Xe của khách: toàn nền tảng như Customer; mỗi khách tối đa vài xe, không trùng biển số.</summary>
    public void Configure(EntityTypeBuilder<CustomerVehicle> e)
    {
        e.Property(x => x.BienSo).HasMaxLength(VehiclePlate.MaxLength).IsUnicode(false).IsRequired();
        e.HasIndex(x => new { x.CustomerId, x.BienSo }).IsUnique();
        e.HasIndex(x => x.BienSo);
        e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<FleetCompany> e)
    {
        e.Property(x => x.Ten).HasMaxLength(150).IsRequired();
        e.Property(x => x.MaSoThue).HasMaxLength(20).IsUnicode(false);
        e.Property(x => x.NguoiLienHe).HasMaxLength(100);
        e.Property(x => x.SoDienThoai).HasMaxLength(15).IsUnicode(false);
        e.Property(x => x.Email).HasMaxLength(150);
        e.Property(x => x.GhiChu).HasMaxLength(500);
        e.Property(x => x.HeSoDiem).HasPrecision(4, 2).HasDefaultValue(1m);
        e.HasIndex(x => new { x.TenantId, x.Ten });
        e.HasMany(x => x.Vehicles).WithOne(x => x.FleetCompany).HasForeignKey(x => x.FleetCompanyId).OnDelete(DeleteBehavior.Cascade);
        e.HasMany(x => x.Drivers).WithOne(x => x.FleetCompany).HasForeignKey(x => x.FleetCompanyId).OnDelete(DeleteBehavior.Cascade);
    }

    /// <summary>Một biển số chỉ thuộc một doanh nghiệp trong cùng chủ đầu tư.</summary>
    public void Configure(EntityTypeBuilder<FleetVehicle> e)
    {
        e.Property(x => x.BienSo).HasMaxLength(VehiclePlate.MaxLength).IsUnicode(false).IsRequired();
        e.Property(x => x.GhiChu).HasMaxLength(100);
        e.HasIndex(x => new { x.TenantId, x.BienSo }).IsUnique();
    }

    /// <summary>Một SĐT tài xế chỉ thuộc một doanh nghiệp trong cùng chủ đầu tư.</summary>
    public void Configure(EntityTypeBuilder<FleetDriver> e)
    {
        e.Property(x => x.SoDienThoai).HasMaxLength(15).IsUnicode(false).IsRequired();
        e.Property(x => x.HoTen).HasMaxLength(100);
        e.HasIndex(x => new { x.TenantId, x.SoDienThoai }).IsUnique();
    }
}
