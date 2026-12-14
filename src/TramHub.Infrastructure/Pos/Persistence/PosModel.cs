using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TramHub.Core.Pos;

namespace TramHub.Infrastructure.Pos;

/// <summary>Cấu hình bảng module Bán hàng (bộ lọc chủ đầu tư do AppDbContext tự gắn).</summary>
internal sealed class PosModel :
    IEntityTypeConfiguration<PosProduct>,
    IEntityTypeConfiguration<PosOrder>,
    IEntityTypeConfiguration<PosOrderLine>,
    IEntityTypeConfiguration<PosSetting>,
    IEntityTypeConfiguration<PosShop>,
    IEntityTypeConfiguration<PosShopStaff>,
    IEntityTypeConfiguration<PosShopPayout>
{
    public void Configure(EntityTypeBuilder<PosProduct> e)
    {
        e.Property(x => x.Ten).HasMaxLength(120).IsRequired();
        e.Property(x => x.Nhom).HasMaxLength(50);
        e.Property(x => x.Gia).HasPrecision(14, 0);
        e.HasIndex(x => new { x.TenantId, x.DangBan, x.ThuTu });
        e.HasOne(x => x.Station).WithMany().HasForeignKey(x => x.StationId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Shop).WithMany().HasForeignKey(x => x.ShopId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(x => x.ShopId);
    }

    public void Configure(EntityTypeBuilder<PosOrder> e)
    {
        e.Property(x => x.SoHoaDon).HasMaxLength(20).IsUnicode(false).IsRequired();
        e.HasIndex(x => x.SoHoaDon).IsUnique();
        e.Property(x => x.ViTri).HasMaxLength(50);
        e.Property(x => x.SoDienThoai).HasMaxLength(15).IsUnicode(false);
        e.Property(x => x.GhiChu).HasMaxLength(300);
        e.Property(x => x.NguoiThu).HasMaxLength(150);
        e.Property(x => x.LyDoHuy).HasMaxLength(300);
        foreach (var p in new[] { nameof(PosOrder.TongTien), nameof(PosOrder.TienTruBangDiem), nameof(PosOrder.TienMat), nameof(PosOrder.ChuyenKhoan) })
            e.Property(p).HasPrecision(14, 0);
        e.HasIndex(x => new { x.TenantId, x.StationId, x.TrangThai, x.TaoLuc });
        e.HasOne(x => x.Station).WithMany().HasForeignKey(x => x.StationId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Shop).WithMany().HasForeignKey(x => x.ShopId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(x => new { x.TenantId, x.ShopId, x.TrangThai, x.ThanhToanLuc });
        e.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<PosOrderLine> e)
    {
        e.Property(x => x.TenMon).HasMaxLength(120).IsRequired();
        e.Property(x => x.DonGia).HasPrecision(14, 0);
        e.Ignore(x => x.ThanhTien);
    }

    public void Configure(EntityTypeBuilder<PosSetting> e)
    {
        e.HasIndex(x => x.TenantId).IsUnique();
    }

    public void Configure(EntityTypeBuilder<PosShop> e)
    {
        e.Property(x => x.Ten).HasMaxLength(120).IsRequired();
        e.Property(x => x.ChuQuan).HasMaxLength(150);
        e.Property(x => x.SoDienThoai).HasMaxLength(15).IsUnicode(false);
        e.HasIndex(x => new { x.TenantId, x.StationId });
        e.HasOne(x => x.Station).WithMany().HasForeignKey(x => x.StationId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<PosShopStaff> e)
    {
        e.Property(x => x.UserId).HasMaxLength(450).IsRequired();
        e.HasIndex(x => new { x.ShopId, x.UserId }).IsUnique();
        e.HasIndex(x => x.UserId);
        e.HasOne(x => x.Shop).WithMany().HasForeignKey(x => x.ShopId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<PosShopPayout> e)
    {
        foreach (var p in new[] { nameof(PosShopPayout.DoanhThu), nameof(PosShopPayout.TienTruBangDiem), nameof(PosShopPayout.TienDiemCong),
                                  nameof(PosShopPayout.TienQua), nameof(PosShopPayout.SoTien) })
            e.Property<decimal>(p).HasPrecision(14, 0);
        e.Property(x => x.GhiChu).HasMaxLength(300);
        e.Property(x => x.NguoiChot).HasMaxLength(150);
        e.HasIndex(x => new { x.ShopId, x.Thang }).IsUnique();   // mỗi quán chốt một lần / tháng
        e.HasIndex(x => new { x.TenantId, x.Thang });
        e.HasOne(x => x.Shop).WithMany().HasForeignKey(x => x.ShopId).OnDelete(DeleteBehavior.Restrict);
    }
}
