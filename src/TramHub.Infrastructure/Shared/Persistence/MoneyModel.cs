using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TramHub.Core.Shared.Wallet;

namespace TramHub.Infrastructure.Shared;

/// <summary>Ví tiền khách nạp trước.</summary>
internal sealed class MoneyModel : IEntityTypeConfiguration<MoneyLedger>, IEntityTypeConfiguration<MoneyHold>, IEntityTypeConfiguration<MoneyTopUp>
{
    public void Configure(EntityTypeBuilder<MoneyLedger> e)
    {
        e.Property(x => x.SoTien).HasPrecision(14, 0);
        e.Property(x => x.ReferenceId).HasMaxLength(100).IsUnicode(false).IsRequired();
        e.Property(x => x.NguoiThuId).HasMaxLength(450);
        e.Property(x => x.NguoiThucHien).HasMaxLength(150);
        e.Property(x => x.GhiChu).HasMaxLength(300);
        e.HasIndex(x => new { x.TenantId, x.ReferenceId, x.Loai }).IsUnique(); // chặn nạp / trừ / trả lại hai lần
        e.HasIndex(x => new { x.CustomerId, x.TenantId });
        e.HasIndex(x => new { x.TenantId, x.ThoiGian });
        e.HasIndex(x => new { x.TenantId, x.NguoiThuId, x.ChotCaId });
        e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<MoneyHold> e)
    {
        e.Property(x => x.SoTien).HasPrecision(14, 0);
        e.Property(x => x.ReferenceId).HasMaxLength(40).IsUnicode(false).IsRequired();
        e.Property(x => x.GhiChu).HasMaxLength(300);
        e.HasIndex(x => new { x.TenantId, x.ReferenceId }).IsUnique();
        e.HasIndex(x => new { x.CustomerId, x.TenantId, x.TrangThai });
        e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<MoneyTopUp> e)
    {
        e.Property(x => x.Ma).HasMaxLength(20).IsUnicode(false).IsRequired();
        e.Property(x => x.SoTien).HasPrecision(14, 0);
        e.HasIndex(x => x.Ma).IsUnique();
        e.HasIndex(x => new { x.TenantId, x.TrangThai, x.TaoLuc });
        e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
    }
}
