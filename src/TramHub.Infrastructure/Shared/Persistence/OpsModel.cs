using TramHub.Core.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace TramHub.Infrastructure.Shared;

/// <summary>Sổ thu – chi và sự cố / bảo trì trụ (vận hành trạm).</summary>
internal sealed class OpsModel : IEntityTypeConfiguration<CashEntry>, IEntityTypeConfiguration<Incident>, IEntityTypeConfiguration<CashHandover>
{
    public void Configure(EntityTypeBuilder<CashHandover> e)
    {
        e.Property(x => x.UserId).HasMaxLength(450).IsRequired();
        e.Property(x => x.HoTen).HasMaxLength(150).IsRequired();
        e.Property(x => x.TienHeThong).HasPrecision(14, 0);
        e.Property(x => x.TienDungGiuaChung).HasPrecision(14, 0);
        e.Property(x => x.TienNop).HasPrecision(14, 0);
        e.Property(x => x.TienNhan).HasPrecision(14, 0);
        e.Property(x => x.GhiChu).HasMaxLength(300);
        e.Property(x => x.GhiChuNhan).HasMaxLength(300);
        e.Property(x => x.NguoiNhan).HasMaxLength(150);
        e.Ignore(x => x.ChenhLech);
        e.HasIndex(x => new { x.TenantId, x.QuanId, x.TrangThai, x.TaoLuc });
    }

    public void Configure(EntityTypeBuilder<CashEntry> e)
    {
        e.Property(x => x.Ngay).HasColumnType("date");
        e.Property(x => x.SoTien).HasPrecision(14, 0);
        e.Property(x => x.GhiChu).HasMaxLength(300);
        e.Property(x => x.NguoiTao).HasMaxLength(150);
        e.HasIndex(x => new { x.TenantId, x.Ngay });
        e.HasOne(x => x.Station).WithMany().HasForeignKey(x => x.StationId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<Incident> e)
    {
        e.Property(x => x.Tru).HasMaxLength(100);
        e.Property(x => x.TieuDe).HasMaxLength(200).IsRequired();
        e.Property(x => x.MoTa).HasMaxLength(1000);
        e.Property(x => x.NguoiBao).HasMaxLength(150);
        e.Property(x => x.NguoiXuLy).HasMaxLength(150);
        e.Property(x => x.KetQua).HasMaxLength(1000);
        e.Property(x => x.ChiPhi).HasPrecision(14, 0);
        e.Property(x => x.HenNgay).HasColumnType("date");
        e.HasIndex(x => new { x.TenantId, x.TrangThai });
        e.HasOne(x => x.Station).WithMany().HasForeignKey(x => x.StationId).OnDelete(DeleteBehavior.Restrict);
    }
}
