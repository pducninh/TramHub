using EVStation.Core.Entities;
using EVStation.Core.Tenancy;
using EVStation.Core.Wallet;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EVStation.Infrastructure.Data;

public class AppDbContext : IdentityDbContext<ApplicationUser>
{
    private readonly ITenantContext _tenant;

    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant) : base(options)
    {
        _tenant = tenant;
    }

    // Đọc trong Global Query Filter — EF tham số hóa theo từng DbContext.
    public int? CurrentTenantId => _tenant.TenantId;
    public bool BypassTenantFilter => _tenant.IsSuperAdmin;

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Station> Stations => Set<Station>();
    public DbSet<Charger> Chargers => Set<Charger>();
    public DbSet<ChargingSession> ChargingSessions => Set<ChargingSession>();
    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();
    public DbSet<StaffStation> StaffStations => Set<StaffStation>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<PointClaim> PointClaims => Set<PointClaim>();
    public DbSet<PointLedger> PointLedgers => Set<PointLedger>();
    public DbSet<PointHold> PointHolds => Set<PointHold>();
    public DbSet<Reward> Rewards => Set<Reward>();
    public DbSet<Redemption> Redemptions => Set<Redemption>();
    public DbSet<AiKey> AiKeys => Set<AiKey>();
    public DbSet<ZaloOa> ZaloOas => Set<ZaloOa>();
    public DbSet<ZaloFollower> ZaloFollowers => Set<ZaloFollower>();
    public DbSet<ZaloInbound> ZaloInbounds => Set<ZaloInbound>();
    public DbSet<ZaloOutbound> ZaloOutbounds => Set<ZaloOutbound>();
    public DbSet<CustomerOtp> CustomerOtps => Set<CustomerOtp>();
    public DbSet<ZaloLinkCode> ZaloLinkCodes => Set<ZaloLinkCode>();
    public DbSet<ScheduledJobRun> ScheduledJobRuns => Set<ScheduledJobRun>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<ApplicationUser>(e =>
        {
            e.Property(x => x.HoTen).HasMaxLength(150);
            e.HasOne(x => x.Tenant).WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Tenant>(e =>
        {
            e.Property(x => x.Ten).HasMaxLength(200).IsRequired();
            e.Property(x => x.NguoiLienHe).HasMaxLength(150);
            e.Property(x => x.SoDienThoai).HasMaxLength(20);
            e.Property(x => x.Email).HasMaxLength(150);
            e.Property(x => x.DiaChi).HasMaxLength(300);
        });

        b.Entity<Station>(e =>
        {
            e.Property(x => x.MaTram).HasMaxLength(50).IsRequired();
            e.HasIndex(x => x.MaTram).IsUnique();
            e.Property(x => x.TenTram).HasMaxLength(200).IsRequired();
            e.Property(x => x.DiaChi).HasMaxLength(300);
            e.Property(x => x.TenNhanDien).HasMaxLength(1000);
            e.Property(x => x.DonGiaKwh).HasPrecision(12, 2);
            e.HasIndex(x => x.TenantId);
            e.HasOne(x => x.Tenant).WithMany(t => t.Stations).HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(x => BypassTenantFilter || x.TenantId == CurrentTenantId);
        });

        b.Entity<Charger>(e =>
        {
            e.Property(x => x.Model).HasMaxLength(100).IsRequired();
            e.HasIndex(x => new { x.StationId, x.Model }).IsUnique();
            e.HasOne(x => x.Station).WithMany(s => s.Chargers).HasForeignKey(x => x.StationId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => BypassTenantFilter || x.TenantId == CurrentTenantId);
        });

        b.Entity<ChargingSession>(e =>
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
            e.HasQueryFilter(x => BypassTenantFilter || x.TenantId == CurrentTenantId);
        });

        b.Entity<ImportBatch>(e =>
        {
            e.Property(x => x.TenFile).HasMaxLength(260);
            e.Property(x => x.Sha256).HasMaxLength(64).IsUnicode(false);
            e.Property(x => x.TongKwhMoi).HasPrecision(14, 3);
            e.Property(x => x.NguoiNhapTen).HasMaxLength(150);
            e.HasIndex(x => new { x.TenantId, x.ThoiGian });
            e.HasQueryFilter(x => BypassTenantFilter || x.TenantId == CurrentTenantId);
        });

        b.Entity<StaffStation>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.StationId }).IsUnique();
            e.HasOne(x => x.Station).WithMany().HasForeignKey(x => x.StationId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => BypassTenantFilter || x.TenantId == CurrentTenantId);
        });

        b.Entity<AuditLog>(e =>
        {
            e.Property(x => x.HanhDong).HasMaxLength(100);
            e.Property(x => x.UserName).HasMaxLength(150);
            e.HasIndex(x => new { x.TenantId, x.ThoiGian });
        });

        // Khách hàng: toàn nền tảng (không lọc theo chủ đầu tư).
        b.Entity<Customer>(e =>
        {
            e.Property(x => x.SoDienThoai).HasMaxLength(15).IsUnicode(false).IsRequired();
            e.HasIndex(x => x.SoDienThoai).IsUnique();
            e.Property(x => x.HoTen).HasMaxLength(150);
            e.Property(x => x.BienSo).HasMaxLength(20);
            e.Property(x => x.MatKhauHash).HasMaxLength(200);
            e.Property(x => x.KichHoatTokenHash).HasMaxLength(64).IsUnicode(false);
            e.Property(x => x.BaoMatStamp).HasMaxLength(32).IsUnicode(false);
            e.Ignore(x => x.DaKichHoat);
        });

        b.Entity<PointClaim>(e =>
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
            e.HasQueryFilter(x => BypassTenantFilter || x.TenantId == CurrentTenantId);
        });

        b.Entity<PointLedger>(e =>
        {
            e.Property(x => x.GhiChu).HasMaxLength(500);
            e.Property(x => x.NguoiTaoTen).HasMaxLength(150);
            e.Property(x => x.ReferenceId).HasMaxLength(SourceModules.ReferenceMaxLength);
            e.HasIndex(x => new { x.CustomerId, x.TenantId });
            e.HasIndex(x => new { x.SourceModule, x.ReferenceId });
            // Mỗi phiếu chỉ cộng điểm một lần (chặn hai người duyệt cùng lúc).
            e.HasIndex(x => x.ClaimId).IsUnique().HasFilter("[ClaimId] IS NOT NULL AND [Loai] = 1");
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(x => BypassTenantFilter || x.TenantId == CurrentTenantId);
        });

        b.Entity<PointHold>(e =>
        {
            e.Property(x => x.ReferenceId).HasMaxLength(SourceModules.ReferenceMaxLength);
            e.Property(x => x.GhiChu).HasMaxLength(500);
            e.HasIndex(x => new { x.SourceModule, x.ReferenceId }).IsUnique();
            e.HasIndex(x => new { x.CustomerId, x.TenantId, x.TrangThai });
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(x => BypassTenantFilter || x.TenantId == CurrentTenantId);
        });

        b.Entity<Reward>(e =>
        {
            e.Property(x => x.Ten).HasMaxLength(150).IsRequired();
            e.Property(x => x.MoTa).HasMaxLength(500);
            e.HasIndex(x => x.TenantId);
            e.HasQueryFilter(x => BypassTenantFilter || x.TenantId == CurrentTenantId);
        });

        b.Entity<Redemption>(e =>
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
            e.HasQueryFilter(x => BypassTenantFilter || x.TenantId == CurrentTenantId);
        });

        b.Entity<AiKey>(e =>
        {
            e.Property(x => x.Ten).HasMaxLength(100).IsRequired();
            e.Property(x => x.Model).HasMaxLength(100).IsRequired();
            e.Property(x => x.KhoaMaHoa).HasMaxLength(2000).IsRequired();
            e.Property(x => x.DuoiKhoa).HasMaxLength(8);
            e.Property(x => x.LoiCuoi).HasMaxLength(500);
        });

        // ---- GĐ4: Zalo OA (bảng cấp nền tảng — tự lọc theo chủ đầu tư ở trang quản trị) ----
        b.Entity<ZaloOa>(e =>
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
        });

        b.Entity<ZaloFollower>(e =>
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
        });

        b.Entity<ZaloInbound>(e =>
        {
            e.Property(x => x.SuKien).HasMaxLength(60).IsUnicode(false);
            e.Property(x => x.ZaloUserId).HasMaxLength(50).IsUnicode(false);
            e.Property(x => x.MsgId).HasMaxLength(100).IsUnicode(false);
            e.HasIndex(x => new { x.ZaloOaId, x.MsgId }).IsUnique().HasFilter("[MsgId] IS NOT NULL");
            e.HasIndex(x => new { x.XuLyLuc, x.Id });
            e.Property(x => x.Loi).HasMaxLength(500);
        });

        b.Entity<ZaloOutbound>(e =>
        {
            e.Property(x => x.ZaloUserId).HasMaxLength(50).IsUnicode(false);
            e.Property(x => x.Loai).HasMaxLength(30).IsUnicode(false);
            e.Property(x => x.NoiDung).HasMaxLength(4000);
            e.Property(x => x.Loi).HasMaxLength(500);
            e.HasIndex(x => new { x.TrangThai, x.TaoLuc });
            e.HasIndex(x => new { x.ZaloOaId, x.TaoLuc });
        });

        b.Entity<CustomerOtp>(e =>
        {
            e.Property(x => x.MaHash).HasMaxLength(64).IsUnicode(false);
            e.HasIndex(x => new { x.CustomerId, x.TaoLuc });
        });

        b.Entity<ZaloLinkCode>(e =>
        {
            e.Property(x => x.Ma).HasMaxLength(10).IsUnicode(false).IsRequired();
            e.HasIndex(x => x.Ma);
            e.Property(x => x.UserId).HasMaxLength(450);
        });

        b.Entity<ScheduledJobRun>(e =>
        {
            e.Property(x => x.Khoa).HasMaxLength(100).IsUnicode(false).IsRequired();
            e.HasIndex(x => new { x.Khoa, x.Ngay }).IsUnique();
            e.Property(x => x.KetQua).HasMaxLength(500);
        });
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyTenantRules();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ApplyTenantRules();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// Bản ghi mới tự nhận chủ đầu tư đang đăng nhập; CẤM ghi dữ liệu sang chủ đầu tư khác.
    /// </summary>
    private void ApplyTenantRules()
    {
        foreach (var entry in ChangeTracker.Entries<ITenantOwned>())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;

            if (_tenant.IsSuperAdmin)
            {
                if (entry.Entity.TenantId == 0)
                    throw new InvalidOperationException($"{entry.Entity.GetType().Name}: chưa gán chủ đầu tư.");
                continue;
            }

            var current = _tenant.TenantId
                ?? throw new InvalidOperationException("Không xác định được chủ đầu tư của người đang thao tác.");

            if (entry.State == EntityState.Added && entry.Entity.TenantId == 0)
                entry.Entity.TenantId = current;

            if (entry.Entity.TenantId != current)
                throw new InvalidOperationException("Không được ghi dữ liệu của chủ đầu tư khác.");
        }
    }
}
