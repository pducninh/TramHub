using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TramHub.Core.CarWash;

namespace TramHub.Infrastructure.CarWash;

/// <summary>Cấu hình bảng cho module Rửa xe tự động IoT (bộ lọc đa chủ đầu tư được AppDbContext tự gắn).</summary>
internal sealed class CarWashModel :
    IEntityTypeConfiguration<CarWashBay>,
    IEntityTypeConfiguration<CarWashPackage>,
    IEntityTypeConfiguration<CarWashSession>,
    IEntityTypeConfiguration<CarWashSetting>,
    IEntityTypeConfiguration<CarWashPromotion>,
    IEntityTypeConfiguration<CarWashPayment>,
    IEntityTypeConfiguration<CarWashFirmware>
{
    /// <summary>Chương trình ESP32 cập nhật từ xa — bảng cấp nền tảng (không ITenantOwned).</summary>
    public void Configure(EntityTypeBuilder<CarWashFirmware> e)
    {
        e.Property(x => x.PhienBan).HasMaxLength(20).IsUnicode(false).IsRequired();
        e.HasIndex(x => x.PhienBan).IsUnique();
        e.Property(x => x.TenTep).HasMaxLength(40).IsUnicode(false).IsRequired();
        e.Property(x => x.Sha256).HasMaxLength(64).IsUnicode(false).IsRequired();
        e.Property(x => x.ChuKy).HasMaxLength(200).IsUnicode(false).IsRequired();
        e.Property(x => x.GhiChu).HasMaxLength(500);
        e.Property(x => x.MaThietBiThuNghiem).HasMaxLength(500).IsUnicode(false);
        e.Property(x => x.NguoiTaiLen).HasMaxLength(100);
    }

    public void Configure(EntityTypeBuilder<CarWashPayment> e)
    {
        e.Property(x => x.MaGiaoDich).HasMaxLength(100).IsUnicode(false).IsRequired();
        e.HasIndex(x => new { x.TenantId, x.MaGiaoDich }).IsUnique();
        e.HasIndex(x => new { x.TenantId, x.NhanLuc });
        e.Property(x => x.SoTien).HasPrecision(18, 0);
        e.Property(x => x.NoiDung).HasMaxLength(500);
        e.Property(x => x.GhiChu).HasMaxLength(300);
        e.Property(x => x.NguoiXuLy).HasMaxLength(100);
        e.HasOne(x => x.Session).WithMany().HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<CarWashBay> e)
    {
        e.Property(x => x.ThietBi).HasDefaultValue(CarWashMachines.MayRua).HasSentinel(CarWashMachines.MayRua);
        e.Property(x => x.MaThietBi).HasMaxLength(32).IsUnicode(false).IsRequired();
        e.HasIndex(x => x.MaThietBi).IsUnique();
        e.Property(x => x.TenKhoang).HasMaxLength(100).IsRequired();
        e.Property(x => x.MoTa).HasMaxLength(300);
        e.Property(x => x.DeviceSecretHash).HasMaxLength(64).IsUnicode(false).IsRequired();
        e.Property(x => x.IpGanNhat).HasMaxLength(45).IsUnicode(false);
        e.Property(x => x.FirmwareVersion).HasMaxLength(32);
        e.Property(x => x.LoiCapNhat).HasMaxLength(200);
        e.HasIndex(x => new { x.TenantId, x.StationId, x.DangHoatDong });
        e.HasOne(x => x.Station).WithMany().HasForeignKey(x => x.StationId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<CarWashPackage> e)
    {
        e.Property(x => x.TenGoi).HasMaxLength(100).IsRequired();
        e.Property(x => x.ThietBi).HasDefaultValue(CarWashMachines.MayRua).HasSentinel(CarWashMachines.MayRua);
        e.Property(x => x.MoTa).HasMaxLength(300);
        e.Property(x => x.GiaTien).HasPrecision(18, 0);
        e.Property(x => x.DienDuKienKwh).HasPrecision(8, 3);
        e.Property(x => x.ChiPhiVatTuVnd).HasPrecision(18, 0);
        e.HasIndex(x => new { x.TenantId, x.DangMo, x.ThuTu });
        e.HasOne(x => x.Station).WithMany().HasForeignKey(x => x.StationId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<CarWashSession> e)
    {
        e.Property(x => x.MaLuot).HasMaxLength(40).IsUnicode(false).IsRequired();
        e.HasIndex(x => x.MaLuot).IsUnique();
        e.Property(x => x.TenGoi).HasMaxLength(100).IsRequired();
        e.Property(x => x.ThietBi).HasDefaultValue(CarWashMachines.MayRua).HasSentinel(CarWashMachines.MayRua);
        e.Property(x => x.SoTien).HasPrecision(18, 0);
        e.Property(x => x.DienDuKienKwh).HasPrecision(8, 3);
        e.Property(x => x.DonGiaDienVnd).HasPrecision(18, 0);
        e.Property(x => x.ChiPhiDienVnd).HasPrecision(18, 0);
        e.Property(x => x.ChiPhiVatTuVnd).HasPrecision(18, 0);
        e.Property(x => x.LyDoLoi).HasMaxLength(300);
        e.Property(x => x.NguoiKichHoat).HasMaxLength(100);
        e.Property(x => x.NguoiXacNhanThanhToan).HasMaxLength(100);
        e.Property(x => x.TenKhuyenMai).HasMaxLength(120);
        e.Property(x => x.GhiChu).HasMaxLength(300);
        e.Property(x => x.NguoiThuId).HasMaxLength(450);
        e.HasIndex(x => x.MoneyHoldId).HasFilter("[MoneyHoldId] IS NOT NULL");
        e.HasIndex(x => new { x.TenantId, x.NguoiThuId, x.ChotCaId });
        e.Property(x => x.SoTienGiam).HasPrecision(18, 0);
        e.HasIndex(x => new { x.BayId, x.TrangThai, x.HetHanLenhLuc });
        e.HasIndex(x => new { x.TenantId, x.TrangThai, x.TaoLuc });
        e.HasIndex(x => new { x.TenantId, x.CustomerId, x.TrangThai, x.TaoLuc });
        // Chỉ cho phép tối đa 1 lượt đang chờ thiết bị (0) hoặc đang rửa (1) trên cùng 1 khoang.
        // Trạng thái ChoThanhToan (6) KHÔNG khóa khoang để khách mở QR rồi bỏ đi không làm kẹt máy.
        e.HasIndex(x => x.BayId)
            .HasDatabaseName("UX_CarWashSessions_BayId_Active")
            .IsUnique()
            .HasFilter("[TrangThai] IN (0, 1)");
        e.HasOne(x => x.Station).WithMany().HasForeignKey(x => x.StationId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Bay).WithMany().HasForeignKey(x => x.BayId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Package).WithMany().HasForeignKey(x => x.PackageId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Promotion).WithMany().HasForeignKey(x => x.PromotionId).OnDelete(DeleteBehavior.SetNull);
    }

    public void Configure(EntityTypeBuilder<CarWashPromotion> e)
    {
        e.Property(x => x.Ten).HasMaxLength(120).IsRequired();
        e.Property(x => x.MoTa).HasMaxLength(300);
        e.Property(x => x.GiaTriGiam).HasPrecision(18, 2);
        e.Property(x => x.GiamToiDaVnd).HasPrecision(18, 0);
        e.Property(x => x.SacToiThieuKwh).HasPrecision(10, 2);
        e.HasIndex(x => new { x.TenantId, x.DangBat, x.UuTien });
        e.HasOne(x => x.Station).WithMany().HasForeignKey(x => x.StationId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Package).WithMany().HasForeignKey(x => x.PackageId).OnDelete(DeleteBehavior.SetNull);
    }

    public void Configure(EntityTypeBuilder<CarWashSetting> e)
    {
        e.HasIndex(x => x.TenantId).IsUnique();
        e.Property(x => x.BankBin).HasMaxLength(12).IsUnicode(false);
        e.Property(x => x.BankName).HasMaxLength(80);
        e.Property(x => x.BankAccountNo).HasMaxLength(32).IsUnicode(false);
        e.Property(x => x.BankAccountName).HasMaxLength(120);
        e.Property(x => x.DonGiaDienVnd).HasPrecision(18, 0);
        e.Property(x => x.SePayKhoaHash).HasMaxLength(64).IsUnicode(false);
    }
}
