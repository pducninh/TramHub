using EVStation.Core.Channels.Zalo;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EVStation.Infrastructure.Channels.Zalo;

/// <summary>
/// Cấu hình bảng kênh Zalo OA. Các bảng này ở cấp nền tảng (OA chung có TenantId = null) —
/// KHÔNG tự lọc theo chủ đầu tư, trang quản trị phải tự lọc.
/// </summary>
internal sealed class ZaloModel :
    IEntityTypeConfiguration<ZaloOa>,
    IEntityTypeConfiguration<ZaloFollower>,
    IEntityTypeConfiguration<ZaloInbound>,
    IEntityTypeConfiguration<ZaloOutbound>,
    IEntityTypeConfiguration<ZaloLinkCode>
{
    public void Configure(EntityTypeBuilder<ZaloOa> e)
    {
        e.Property(x => x.Ten).HasMaxLength(150).IsRequired();
        e.Property(x => x.OaId).HasMaxLength(50).IsUnicode(false).IsRequired();
        e.HasIndex(x => x.OaId).IsUnique();
        e.Property(x => x.AppId).HasMaxLength(50).IsUnicode(false).IsRequired();
        e.HasIndex(x => x.AppId);
        e.Property(x => x.AppSecretMaHoa).HasMaxLength(2000);
        e.Property(x => x.OaSecretMaHoa).HasMaxLength(2000);
        e.Property(x => x.AccessTokenMaHoa).HasMaxLength(4000);
        e.Property(x => x.RefreshTokenMaHoa).HasMaxLength(4000);
        e.Property(x => x.LoiCuoi).HasMaxLength(500);
        // Mỗi chủ đầu tư tối đa 1 OA riêng; OA chung của nền tảng có TenantId = null.
        e.HasIndex(x => x.TenantId).IsUnique().HasFilter("[TenantId] IS NOT NULL");
        e.HasOne(x => x.Tenant).WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<ZaloFollower> e)
    {
        e.Property(x => x.ZaloUserId).HasMaxLength(50).IsUnicode(false).IsRequired();
        e.HasIndex(x => new { x.ZaloOaId, x.ZaloUserId }).IsUnique();
        e.Property(x => x.TenHienThi).HasMaxLength(150);
        e.Property(x => x.UserId).HasMaxLength(450);
        e.Property(x => x.TrangThai).HasMaxLength(30);
        e.Property(x => x.SoDienThoaiTam).HasMaxLength(15).IsUnicode(false);
        e.HasIndex(x => x.CustomerId);
        e.HasIndex(x => x.UserId);
        e.HasOne(x => x.ZaloOa).WithMany().HasForeignKey(x => x.ZaloOaId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.SetNull);
    }

    public void Configure(EntityTypeBuilder<ZaloInbound> e)
    {
        e.Property(x => x.SuKien).HasMaxLength(60).IsUnicode(false);
        e.Property(x => x.ZaloUserId).HasMaxLength(50).IsUnicode(false);
        e.Property(x => x.MsgId).HasMaxLength(100).IsUnicode(false);
        e.HasIndex(x => new { x.ZaloOaId, x.MsgId }).IsUnique().HasFilter("[MsgId] IS NOT NULL");
        e.HasIndex(x => new { x.XuLyLuc, x.Id });
        e.Property(x => x.Loi).HasMaxLength(500);
    }

    public void Configure(EntityTypeBuilder<ZaloOutbound> e)
    {
        e.Property(x => x.ZaloUserId).HasMaxLength(50).IsUnicode(false);
        e.Property(x => x.Loai).HasMaxLength(30).IsUnicode(false);
        e.Property(x => x.NoiDung).HasMaxLength(4000);
        e.Property(x => x.Loi).HasMaxLength(500);
        e.HasIndex(x => new { x.TrangThai, x.TaoLuc });
        e.HasIndex(x => new { x.ZaloOaId, x.TaoLuc });
    }

    public void Configure(EntityTypeBuilder<ZaloLinkCode> e)
    {
        e.Property(x => x.Ma).HasMaxLength(10).IsUnicode(false).IsRequired();
        e.HasIndex(x => x.Ma);
        e.Property(x => x.UserId).HasMaxLength(450);
    }
}
