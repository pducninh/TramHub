using TramHub.Core.Shared.Billing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace TramHub.Infrastructure.Shared;

/// <summary>Đại lý và hoa hồng đại lý (bảng cấp nền tảng — chỉ Super Admin).</summary>
internal sealed class AgentModel : IEntityTypeConfiguration<Agent>, IEntityTypeConfiguration<AgentCommission>
{
    public void Configure(EntityTypeBuilder<Agent> e)
    {
        e.Property(x => x.Ma).HasMaxLength(20).IsUnicode(false).IsRequired();
        e.HasIndex(x => x.Ma).IsUnique();
        e.Property(x => x.Ten).HasMaxLength(150).IsRequired();
        e.Property(x => x.SoDienThoai).HasMaxLength(15).IsUnicode(false);
        e.Property(x => x.Email).HasMaxLength(150);
        e.Property(x => x.TaiKhoanNhan).HasMaxLength(300);
        e.Property(x => x.GhiChu).HasMaxLength(500);
        e.Property(x => x.TyLeHoaHong).HasPrecision(5, 2);
    }

    public void Configure(EntityTypeBuilder<AgentCommission> e)
    {
        e.HasIndex(x => x.InvoiceId).IsUnique();
        e.HasIndex(x => new { x.AgentId, x.TrangThai });
        e.Property(x => x.TienTinh).HasPrecision(14, 0);
        e.Property(x => x.SoTien).HasPrecision(14, 0);
        e.Property(x => x.TyLe).HasPrecision(5, 2);
        e.Property(x => x.NguoiTra).HasMaxLength(150);
        e.Property(x => x.GhiChu).HasMaxLength(300);
        e.HasOne(x => x.Agent).WithMany().HasForeignKey(x => x.AgentId).OnDelete(DeleteBehavior.Restrict);
    }
}
