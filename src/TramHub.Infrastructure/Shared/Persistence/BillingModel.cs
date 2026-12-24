using TramHub.Core.Shared.Billing;
using TramHub.Core.Shared.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace TramHub.Infrastructure.Shared;

/// <summary>Bảng gói cước, hóa đơn, thanh toán, lịch sử gói (nền tảng dùng chung).</summary>
internal sealed class BillingModel :
    IEntityTypeConfiguration<Plan>,
    IEntityTypeConfiguration<BillingSettings>,
    IEntityTypeConfiguration<Invoice>,
    IEntityTypeConfiguration<Payment>,
    IEntityTypeConfiguration<PaymentProof>,
    IEntityTypeConfiguration<SubscriptionHistory>,
    IEntityTypeConfiguration<Coupon>,
    IEntityTypeConfiguration<BankTransaction>,
    IEntityTypeConfiguration<EmailMessage>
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
        e.Property(x => x.TenDonVi).HasMaxLength(200);
        e.Property(x => x.DiaChiDonVi).HasMaxLength(300);
        e.Property(x => x.MaSoThue).HasMaxLength(20).IsUnicode(false);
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
        e.Property(x => x.MaGiamGia).HasMaxLength(30).IsUnicode(false);
        e.Property(x => x.TienGiamMa).HasPrecision(14, 0);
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

    public void Configure(EntityTypeBuilder<PaymentProof> e)
    {
        e.Property(x => x.AnhPath).HasMaxLength(300).IsRequired();
        e.Property(x => x.AnhSha256).HasMaxLength(64).IsUnicode(false).IsRequired();
        e.HasIndex(x => x.AnhSha256).IsUnique();
        e.Property(x => x.SoTienDoc).HasPrecision(14, 0);
        e.Property(x => x.NoiDungDoc).HasMaxLength(500);
        e.Property(x => x.SoTaiKhoanDoc).HasMaxLength(40);
        e.Property(x => x.MaGiaoDichDoc).HasMaxLength(100);
        e.Property(x => x.AiNhaCungCap).HasMaxLength(100);
        e.Property(x => x.KetQuaKiem).HasMaxLength(500);
        e.Property(x => x.TamKichHoatDen).HasColumnType("date");
        e.Property(x => x.NguoiGui).HasMaxLength(150);
        e.Property(x => x.NguoiXuLy).HasMaxLength(150);
        e.Property(x => x.LyDo).HasMaxLength(500);
        e.HasIndex(x => new { x.TenantId, x.TrangThai });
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

    public void Configure(EntityTypeBuilder<Coupon> e)
    {
        e.Property(x => x.Ma).HasMaxLength(CouponRules.MaxLength).IsUnicode(false).IsRequired();
        e.HasIndex(x => x.Ma).IsUnique();
        e.Property(x => x.MoTa).HasMaxLength(200);
        e.Property(x => x.PhanTramGiam).HasPrecision(5, 2);
        e.Property(x => x.SoTienGiam).HasPrecision(14, 0);
        e.Property(x => x.HetHan).HasColumnType("date");
        e.Property(x => x.NguoiTao).HasMaxLength(150);
    }

    public void Configure(EntityTypeBuilder<BankTransaction> e)
    {
        e.Property(x => x.Nguon).HasMaxLength(30).IsUnicode(false).IsRequired();
        e.Property(x => x.MaGiaoDich).HasMaxLength(100).IsUnicode(false).IsRequired();
        // Nguồn gửi lại webhook (mạng chập chờn) không tạo giao dịch thứ hai.
        e.HasIndex(x => x.MaGiaoDich).IsUnique();
        e.Property(x => x.SoTien).HasPrecision(14, 0);
        e.Property(x => x.NoiDung).HasMaxLength(500);
        e.Property(x => x.SoTaiKhoan).HasMaxLength(32).IsUnicode(false);
        e.Property(x => x.MaThamChieu).HasMaxLength(100).IsUnicode(false);
        e.Property(x => x.MaHoaDon).HasMaxLength(20).IsUnicode(false);
        e.Property(x => x.GhiChu).HasMaxLength(500);
        e.HasIndex(x => x.NhanLuc);
    }

    public void Configure(EntityTypeBuilder<EmailMessage> e)
    {
        e.Property(x => x.Den).HasMaxLength(200).IsRequired();
        e.Property(x => x.TieuDe).HasMaxLength(200).IsRequired();
        e.Property(x => x.Loai).HasMaxLength(30).IsUnicode(false);
        e.Property(x => x.LoiCuoi).HasMaxLength(500);
        e.HasIndex(x => new { x.GuiLuc, x.SoLanThu });
    }
}
