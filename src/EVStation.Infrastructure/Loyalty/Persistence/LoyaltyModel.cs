using EVStation.Core.Loyalty;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EVStation.Infrastructure.Loyalty;

/// <summary>Cấu hình bảng của module Tích điểm sạc (phiên sạc, nhập Excel, phiếu, quà, mã khuyến mãi).</summary>
internal sealed class LoyaltyModel :
    IEntityTypeConfiguration<Charger>,
    IEntityTypeConfiguration<ChargingSession>,
    IEntityTypeConfiguration<ImportBatch>,
    IEntityTypeConfiguration<PointClaim>,
    IEntityTypeConfiguration<Reward>,
    IEntityTypeConfiguration<Redemption>
{
    public void Configure(EntityTypeBuilder<Charger> e)
    {
        e.Property(x => x.Model).HasMaxLength(100).IsRequired();
        e.HasIndex(x => new { x.StationId, x.Model }).IsUnique();
        e.HasOne(x => x.Station).WithMany().HasForeignKey(x => x.StationId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<ChargingSession> e)
    {
        e.Property(x => x.MaPhien).HasMaxLength(24).IsUnicode(false).IsFixedLength().IsRequired();
        e.HasIndex(x => x.MaPhien).IsUnique();
        e.Property(x => x.Loai).HasMaxLength(50);
        e.Property(x => x.Model).HasMaxLength(100);
        e.Property(x => x.Kwh).HasPrecision(10, 3);
        e.Property(x => x.TongTien).HasPrecision(18, 0);
        e.HasIndex(x => new { x.TenantId, x.BatDau });
        e.HasIndex(x => new { x.StationId, x.BatDau });
        e.HasOne(x => x.Station).WithMany().HasForeignKey(x => x.StationId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.ImportBatch).WithMany().HasForeignKey(x => x.ImportBatchId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<ImportBatch> e)
    {
        e.Property(x => x.TenFile).HasMaxLength(260);
        e.Property(x => x.Sha256).HasMaxLength(64).IsUnicode(false);
        e.Property(x => x.TongKwhMoi).HasPrecision(14, 3);
        e.Property(x => x.NguoiNhapTen).HasMaxLength(150);
        e.HasIndex(x => new { x.TenantId, x.ThoiGian });
    }

    public void Configure(EntityTypeBuilder<PointClaim> e)
    {
        e.Property(x => x.MaPhien).HasMaxLength(24).IsUnicode(false).IsFixedLength().IsRequired();
        e.HasIndex(x => x.MaPhien).IsUnique();
        e.Property(x => x.AnhPath).HasMaxLength(300);
        e.Property(x => x.AnhSha256).HasMaxLength(64).IsUnicode(false);
        e.HasIndex(x => x.AnhSha256);
        e.Property(x => x.AiNhaCungCap).HasMaxLength(30);
        e.Property(x => x.AiModel).HasMaxLength(100);
        e.Property(x => x.AnhKwh).HasPrecision(10, 3);
        e.Property(x => x.AnhTongTien).HasPrecision(18, 0);
        e.Property(x => x.AnhDiaChi).HasMaxLength(500);
        e.Property(x => x.GhiChu).HasMaxLength(2000);
        e.Property(x => x.NguoiXuLyTen).HasMaxLength(150);
        e.HasIndex(x => new { x.TenantId, x.TrangThai, x.NgayGui });
        e.HasIndex(x => new { x.CustomerId, x.NgayGui });
        e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Station).WithMany().HasForeignKey(x => x.StationId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Session).WithMany().HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<Reward> e)
    {
        e.Property(x => x.Ten).HasMaxLength(150).IsRequired();
        e.Property(x => x.MoTa).HasMaxLength(500);
        e.HasIndex(x => x.TenantId);
    }

    public void Configure(EntityTypeBuilder<Redemption> e)
    {
        e.Property(x => x.TenQua).HasMaxLength(150);
        e.Property(x => x.MaKhuyenMai).HasMaxLength(8).IsUnicode(false).IsFixedLength().IsRequired();
        e.HasIndex(x => x.MaKhuyenMai).IsUnique();
        e.Property(x => x.NhanVienXacNhanTen).HasMaxLength(150);
        e.Property(x => x.PhienBan).IsConcurrencyToken();
        e.HasIndex(x => new { x.CustomerId, x.TrangThai });
        e.HasIndex(x => new { x.TenantId, x.NgayDoi });
        e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Reward).WithMany().HasForeignKey(x => x.RewardId).OnDelete(DeleteBehavior.Restrict);
    }
}
