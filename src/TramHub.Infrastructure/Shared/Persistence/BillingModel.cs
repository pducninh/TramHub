using TramHub.Core.Shared.Billing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace TramHub.Infrastructure.Shared;

/// <summary>Bảng gói cước, hóa đơn, thanh toán, lịch sử gói (nền tảng dùng chung).</summary>
internal sealed class BillingModel :
    IEntityTypeConfiguration<Plan>,
    IEntityTypeConfiguration<BillingSettings>,
    IEntityTypeConfiguration<Invoice>,
    IEntityTypeConfiguration<Payment>,
    IEntityTypeConfiguration<SubscriptionHistory>
{
    public void Configure(EntityTypeBuilder<Plan> e)
    {
        e.Property(x => x.Ma).HasMaxLength(30).IsUnicode(false).IsRequired();
        e.HasIndex(x => x.Ma).IsUnique();
        e.Property(x => x.Ten).HasMaxLength(100).IsRequired();
        e.Property(x => x.MoTa).HasMaxLength(500);
        e.Property(x => x.GiaTramThang).HasPrecision(14, 0);
    }

    public void Configure(EntityTypeBuilder<BillingSettings> e)
    {
        e.Property(x => x.Id).ValueGeneratedNever();
        e.Property(x => x.NganHangBin).HasMaxLength(6).IsUnicode(false);
        e.Property(x => x.SoTaiKhoan).HasMaxLength(32).IsUnicode(false);
        e.Property(x => x.TenTaiKhoan).HasMaxLength(100);
        e.Property(x => x.ThueSuatPhanTram).HasPrecision(5, 2);
        e.Property(x => x.KyThanhToan).HasMaxLength(200).IsUnicode(false);
        e.Property(x => x.GiaRuaXeKhoangThang).HasPrecision(14, 0);
        e.Property(x => x.GiaPosTramThang).HasPrecision(14, 0);
        e.Property(x => x.TienThieuChoPhep).HasPrecision(14, 0);
        e.Property(x => x.GhiChuThanhToan).HasMaxLength(500);
        e.Ignore(x => x.CoTaiKhoanNhanTien);
    }

    public void Configure(EntityTypeBuilder<Invoice> e)
    {
        e.Property(x => x.Ma).HasMaxLength(20).IsUnicode(false);
        e.HasIndex(x => x.Ma).IsUnique().HasFilter("[Ma] IS NOT NULL");
        e.Property(x => x.TenGoi).HasMaxLength(100).IsRequired();
        e.Property(x => x.ChiTiet).HasMaxLength(4000);
        foreach (var p in new[] { nameof(Invoice.TienTruocGiam), nameof(Invoice.TienGiam), nameof(Invoice.TienThue), nameof(Invoice.TongTien), nameof(Invoice.DaTra) })
            e.Property<decimal>(p).HasPrecision(14, 0);
        e.Property(x => x.PhanTramGiam).HasPrecision(5, 2);
        e.Property(x => x.ThueSuatPhanTram).HasPrecision(5, 2);
        e.Property(x => x.HanThanhToan).HasColumnType("date");
        e.Property(x => x.KyTu).HasColumnType("date");
        e.Property(x => x.KyDen).HasColumnType("date");
        e.Property(x => x.NguoiTao).HasMaxLength(150);
        e.Property(x => x.GhiChu).HasMaxLength(500);
        e.Property(x => x.HoaDonTenDonVi).HasMaxLength(200);
        e.Property(x => x.HoaDonMaSoThue).HasMaxLength(20).IsUnicode(false);
        e.Property(x => x.HoaDonDiaChi).HasMaxLength(300);
        e.Property(x => x.HoaDonEmail).HasMaxLength(150);
        e.Ignore(x => x.ConThieu);
        e.Ignore(x => x.DangCho);
        e.HasIndex(x => new { x.TenantId, x.TrangThai });
        e.HasOne(x => x.Tenant).WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Plan).WithMany().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<Payment> e)
    {
        e.Property(x => x.SoTien).HasPrecision(14, 0);
        e.Property(x => x.MaGiaoDich).HasMaxLength(100).IsUnicode(false);
        // Một giao dịch ngân hàng chỉ ghi nhận một lần.
        e.HasIndex(x => x.MaGiaoDich).IsUnique().HasFilter("[MaGiaoDich] IS NOT NULL");
        e.Property(x => x.NoiDung).HasMaxLength(500);
        e.Property(x => x.NguoiXacNhan).HasMaxLength(150);
        e.Property(x => x.GhiChu).HasMaxLength(500);
        e.HasIndex(x => x.TenantId);
        e.HasOne(x => x.Invoice).WithMany().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<SubscriptionHistory> e)
    {
        e.Property(x => x.TenGoi).HasMaxLength(100).IsRequired();
        e.Property(x => x.HetHanCu).HasColumnType("date");
        e.Property(x => x.HetHanMoi).HasColumnType("date");
        e.Property(x => x.GhiChu).HasMaxLength(500);
        e.Property(x => x.NguoiThucHien).HasMaxLength(150);
        e.HasIndex(x => x.TenantId);
    }
}
