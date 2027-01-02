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
    IEntityTypeConfiguration<PosShopPayout>,
    IEntityTypeConfiguration<PosShopExpense>,
    IEntityTypeConfiguration<PosTable>,
    IEntityTypeConfiguration<PosVoid>,
    IEntityTypeConfiguration<PosStock>,
    IEntityTypeConfiguration<PosStockMove>,
    IEntityTypeConfiguration<PosPurchase>,
    IEntityTypeConfiguration<PosOptionGroup>,
    IEntityTypeConfiguration<PosOption>,
    IEntityTypeConfiguration<PosProductOption>,
    IEntityTypeConfiguration<PosPromotion>,
    IEntityTypeConfiguration<PosBankPayment>,
    IEntityTypeConfiguration<PosEInvoiceConfig>,
    IEntityTypeConfiguration<PosEInvoice>,
    IEntityTypeConfiguration<PosSoldOut>
{
    public void Configure(EntityTypeBuilder<PosProduct> e)
    {
        e.Property(x => x.Ten).HasMaxLength(120).IsRequired();
        e.Property(x => x.Nhom).HasMaxLength(50);
        e.Property(x => x.Gia).HasPrecision(14, 0);
        e.Property(x => x.AnhTep).HasMaxLength(32).IsUnicode(false);
        e.Property(x => x.MoTa).HasMaxLength(PosPhotoRules.MaxMoTa);
        e.Ignore(x => x.HetMon);
        e.Ignore(x => x.TonKho);
        e.Property(x => x.GiaVon).HasPrecision(14, 0);
        e.Property(x => x.MucSapHet).HasDefaultValue(5).HasSentinel(5);
        e.HasMany(x => x.TuyChon).WithOne().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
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
        e.Property(x => x.NguoiThuId).HasMaxLength(450);
        e.HasIndex(x => new { x.TenantId, x.NguoiThuId, x.ChotCaId });
        e.Property(x => x.LyDoHuy).HasMaxLength(300);
        foreach (var p in new[] { nameof(PosOrder.TongTien), nameof(PosOrder.TienTruBangDiem), nameof(PosOrder.TienMat), nameof(PosOrder.ChuyenKhoan), nameof(PosOrder.TienKhachDua),
                                  nameof(PosOrder.GiamGia), nameof(PosOrder.GiamSoTien), nameof(PosOrder.PhuThu) })
            e.Property(p).HasPrecision(14, 0);
        e.Ignore(x => x.TienThoi);
        e.Ignore(x => x.TienHang);
        e.Property(x => x.LyDoGiam).HasMaxLength(PosEditRules.MaxLyDo);
        e.Property(x => x.TenPhuThu).HasMaxLength(PosPriceRules.MaxTen);
        e.HasIndex(x => x.KhuyenMaiId).HasFilter("[KhuyenMaiId] IS NOT NULL");
        e.HasIndex(x => new { x.TenantId, x.StationId, x.TrangThai, x.TaoLuc });
        e.HasOne(x => x.Station).WithMany().HasForeignKey(x => x.StationId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Shop).WithMany().HasForeignKey(x => x.ShopId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(x => new { x.TenantId, x.ShopId, x.TrangThai, x.ThanhToanLuc });
        e.Property(x => x.TenKhach).HasMaxLength(PosOrder.MaxTenKhachGop);
        e.HasOne(x => x.Table).WithMany().HasForeignKey(x => x.TableId).OnDelete(DeleteBehavior.Restrict);
        // Hai máy cùng thu / gộp / hủy / thêm món một hóa đơn: máy sau bị từ chối thay vì ghi đè số tiền.
        e.Property(x => x.TrangThai).IsConcurrencyToken();
        e.Property(x => x.TongTien).IsConcurrencyToken();
        e.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<PosOrderLine> e)
    {
        e.Property(x => x.TenMon).HasMaxLength(120).IsRequired();
        e.Property(x => x.DonGia).HasPrecision(14, 0);
        e.Property(x => x.GiaVon).HasPrecision(14, 0);
        e.Property(x => x.NguoiGoi).HasMaxLength(PosTableRules.MaxTenKhach);
        e.Property(x => x.TuyChon).HasMaxLength(PosOptionRules.MaxChuoi);
        e.Property(x => x.GhiChu).HasMaxLength(PosOptionRules.MaxGhiChu);
        e.Ignore(x => x.ThanhTien);
    }

    public void Configure(EntityTypeBuilder<PosTable> e)
    {
        e.Property(x => x.Ten).HasMaxLength(PosTableRules.MaxTen).IsRequired();
        e.Property(x => x.KhuVuc).HasMaxLength(PosTableRules.MaxKhuVuc);
        e.Property(x => x.Ma).HasMaxLength(16).IsUnicode(false).IsRequired();
        e.HasIndex(x => x.Ma).IsUnique();
        e.HasIndex(x => new { x.TenantId, x.StationId, x.ShopId, x.DangDung });
        e.HasOne(x => x.Station).WithMany().HasForeignKey(x => x.StationId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Shop).WithMany().HasForeignKey(x => x.ShopId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<PosOptionGroup> e)
    {
        e.Property(x => x.Ten).HasMaxLength(PosOptionRules.MaxTen).IsRequired();
        e.HasIndex(x => new { x.TenantId, x.ShopId });
        e.HasOne(x => x.Shop).WithMany().HasForeignKey(x => x.ShopId).OnDelete(DeleteBehavior.Restrict);
        e.HasMany(x => x.Options).WithOne().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
        e.HasMany(x => x.Products).WithOne(x => x.Group).HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<PosOption> e)
    {
        e.Property(x => x.Ten).HasMaxLength(PosOptionRules.MaxTen).IsRequired();
        e.Property(x => x.GiaThem).HasPrecision(14, 0);
        e.Property(x => x.GiaVon).HasPrecision(14, 0);
    }

    public void Configure(EntityTypeBuilder<PosProductOption> e) => e.HasKey(x => new { x.ProductId, x.GroupId });

    public void Configure(EntityTypeBuilder<PosPromotion> e)
    {
        e.Property(x => x.Ten).HasMaxLength(PosPriceRules.MaxTen).IsRequired();
        e.Property(x => x.Ma).HasMaxLength(PosPriceRules.MaxMa).IsUnicode(false);
        foreach (var p in new[] { nameof(PosPromotion.SoTien), nameof(PosPromotion.ToiDa), nameof(PosPromotion.DonToiThieu) }) e.Property(p).HasPrecision(14, 0);
        e.HasIndex(x => new { x.TenantId, x.ShopId, x.DangBat });
        e.HasOne(x => x.Shop).WithMany().HasForeignKey(x => x.ShopId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Station).WithMany().HasForeignKey(x => x.StationId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<PosStock> e)
    {
        e.Property(x => x.Ton).IsConcurrencyToken();
        e.HasIndex(x => new { x.StationId, x.ProductId }).IsUnique();
        e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<PosStockMove> e)
    {
        e.Property(x => x.DonGia).HasPrecision(14, 0);
        e.Property(x => x.GhiChu).HasMaxLength(PosStockRules.MaxGhiChu);
        e.Property(x => x.NguoiLam).HasMaxLength(150);
        e.HasIndex(x => new { x.OrderId, x.ProductId, x.Loai }).IsUnique().HasFilter("[OrderId] IS NOT NULL");
        e.HasIndex(x => new { x.TenantId, x.StationId, x.ProductId, x.Id });
        e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Purchase).WithMany(x => x.Lines).HasForeignKey(x => x.PurchaseId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<PosPurchase> e)
    {
        e.Property(x => x.NhaCungCap).HasMaxLength(PosStockRules.MaxGhiChu);
        e.Property(x => x.NguoiNhap).HasMaxLength(150);
        e.Property(x => x.NguoiHuy).HasMaxLength(150);
        e.Property(x => x.TongTien).HasPrecision(14, 0);
        e.Property(x => x.HuyLuc).IsConcurrencyToken();
        e.HasIndex(x => new { x.TenantId, x.StationId, x.ShopId, x.Luc });
    }

    public void Configure(EntityTypeBuilder<PosVoid> e)
    {
        e.Property(x => x.SoHoaDon).HasMaxLength(20).IsUnicode(false).IsRequired();
        e.Property(x => x.Mon).HasMaxLength(300).IsRequired();
        e.Property(x => x.LyDo).HasMaxLength(300).IsRequired();
        e.Property(x => x.NguoiLam).HasMaxLength(150).IsRequired();
        e.Property(x => x.NguoiLamId).HasMaxLength(450);
        e.Property(x => x.SoTien).HasPrecision(14, 0);
        e.HasIndex(x => new { x.TenantId, x.Luc });
    }

    public void Configure(EntityTypeBuilder<PosSoldOut> e)
    {
        e.Property(x => x.NguoiBao).HasMaxLength(150);
        e.HasIndex(x => new { x.StationId, x.ProductId }).IsUnique();
        e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<PosSetting> e)
    {
        e.HasIndex(x => x.TenantId).IsUnique();
        Checkout(e);
    }

    /// <summary>Cột thu tiền & in dùng chung cho quầy (PosSetting) và quán (PosShop).</summary>
    private static void Checkout<T>(EntityTypeBuilder<T> e) where T : class, IPosCheckoutConfig
    {
        e.Property(x => x.BankBin).HasMaxLength(6).IsUnicode(false);
        e.Property(x => x.BankAccountNo).HasMaxLength(32).IsUnicode(false);
        e.Property(x => x.BankAccountName).HasMaxLength(100);
        e.Property(x => x.ChanHoaDon).HasMaxLength(200);
        e.Property(x => x.LogoTep).HasMaxLength(32).IsUnicode(false);
        e.Property(x => x.KhoGiayMm).HasDefaultValue(80);
        e.Property(x => x.SePayKhoaHash).HasMaxLength(64).IsUnicode(false);
    }

    public void Configure(EntityTypeBuilder<PosBankPayment> e)
    {
        e.Property(x => x.MaGiaoDich).HasMaxLength(100).IsRequired();
        e.Property(x => x.SoTien).HasPrecision(14, 0);
        e.Property(x => x.NoiDung).HasMaxLength(500);
        e.Property(x => x.GhiChu).HasMaxLength(300);
        e.Property(x => x.NguoiXuLy).HasMaxLength(150);
        e.HasIndex(x => new { x.TenantId, x.ShopId, x.MaGiaoDich }).IsUnique().HasFilter(null);   // ShopId null cũng phải chặn trùng
        e.HasIndex(x => x.OrderId);
    }

    public void Configure(EntityTypeBuilder<PosEInvoiceConfig> e)
    {
        e.Property(x => x.ClientId).HasMaxLength(200).IsRequired();
        e.Property(x => x.SecretMaHoa).HasMaxLength(2000).IsRequired();
        e.Property(x => x.TaiKhoanId).HasMaxLength(64).IsUnicode(false);
        e.Property(x => x.NhaCungCap).HasMaxLength(100);
        e.Property(x => x.MauSo).HasMaxLength(20).IsUnicode(false);
        e.Property(x => x.KyHieu).HasMaxLength(20).IsUnicode(false);
        e.Property(x => x.LoiCuoi).HasMaxLength(500);
        e.HasIndex(x => new { x.TenantId, x.ShopId }).IsUnique().HasFilter(null);
        e.HasOne<PosShop>().WithMany().HasForeignKey(x => x.ShopId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<PosEInvoice> e)
    {
        e.Property(x => x.SoHoaDon).HasMaxLength(20).IsUnicode(false).IsRequired();
        e.Property(x => x.TongTien).HasPrecision(14, 0);
        e.Property(x => x.TienThue).HasPrecision(14, 0);
        e.Property(x => x.TrangThai).IsConcurrencyToken();
        e.Property(x => x.NguoiMua).HasMaxLength(150);
        e.Property(x => x.TenDonVi).HasMaxLength(250);
        e.Property(x => x.MaSoThue).HasMaxLength(20).IsUnicode(false);
        e.Property(x => x.DiaChi).HasMaxLength(300);
        e.Property(x => x.Email).HasMaxLength(150);
        e.Property(x => x.MaTheoDoi).HasMaxLength(100).IsUnicode(false);
        e.Property(x => x.SoHddt).HasMaxLength(30);
        e.Property(x => x.MauSo).HasMaxLength(20).IsUnicode(false);
        e.Property(x => x.KyHieu).HasMaxLength(20);
        e.Property(x => x.PdfUrl).HasMaxLength(1000);
        e.Property(x => x.Loi).HasMaxLength(500);
        e.HasIndex(x => x.OrderId).IsUnique();   // mỗi hóa đơn bán hàng tối đa một hóa đơn điện tử
        e.HasIndex(x => new { x.TrangThai, x.LanToi });
        e.HasIndex(x => new { x.TenantId, x.ShopId, x.TaoLuc });
        e.HasOne(x => x.Order).WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<PosShop> e)
    {
        e.Property(x => x.Ten).HasMaxLength(120).IsRequired();
        e.Property(x => x.ChuQuan).HasMaxLength(150);
        e.Property(x => x.MoTa).HasMaxLength(PosPhotoRules.MaxMoTa);
        e.Property(x => x.GioMoCua).HasMaxLength(PosPhotoRules.MaxGioMoCua);
        e.Property(x => x.SoDienThoai).HasMaxLength(15).IsUnicode(false);
        e.HasIndex(x => new { x.TenantId, x.StationId });
        Checkout(e);
        e.HasOne(x => x.Station).WithMany().HasForeignKey(x => x.StationId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<PosShopStaff> e)
    {
        e.Property(x => x.UserId).HasMaxLength(450).IsRequired();
        e.HasIndex(x => new { x.ShopId, x.UserId }).IsUnique();
        e.HasIndex(x => x.UserId);
        e.HasOne(x => x.Shop).WithMany().HasForeignKey(x => x.ShopId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<PosShopExpense> e)
    {
        e.Property(x => x.Ngay).HasColumnType("date");
        e.Property(x => x.SoTien).HasPrecision(14, 0);
        e.Property(x => x.GhiChu).HasMaxLength(PosExpenseRules.MaxGhiChu);
        e.Property(x => x.NguoiTaoId).HasMaxLength(450).IsRequired();
        e.Property(x => x.NguoiTao).HasMaxLength(150);
        e.Property(x => x.NguoiXoa).HasMaxLength(150);
        // Xóa khoản chi đúng lúc đang chốt ca: bên sau bị từ chối.
        e.Property(x => x.ChotCaId).IsConcurrencyToken();
        e.Property(x => x.XoaLuc).IsConcurrencyToken();
        e.HasIndex(x => new { x.TenantId, x.ShopId, x.Ngay });
        e.HasOne(x => x.Shop).WithMany().HasForeignKey(x => x.ShopId).OnDelete(DeleteBehavior.Restrict);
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
