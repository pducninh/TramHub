using System.Security.Cryptography;
using System.Text;
using EVStation.Core.Entities;
using EVStation.Core.Points;
using EVStation.Core.Modules;
using EVStation.Core.Wallet;
using EVStation.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace EVStation.Infrastructure.Services;

public sealed class WalletInfo
{
    public int TenantId { get; init; }
    public string TenChuDauTu { get; init; } = string.Empty;
    public int SoDu { get; init; }
    public int DiemCho { get; init; }
    public bool ChuDauTuHoatDong { get; init; }
}

public sealed class ServiceResult<T>
{
    public T? Value { get; init; }
    public string? Error { get; init; }
    public bool Ok => Error == null;
    public static ServiceResult<T> Fail(string e) => new() { Error = e };
    public static ServiceResult<T> Success(T v) => new() { Value = v };
}

/// <summary>Tài khoản khách: kích hoạt tại quầy, đăng nhập bằng SĐT + mật khẩu.</summary>
public sealed class CustomerAccountService
{
    public static readonly TimeSpan ActivationLifetime = TimeSpan.FromMinutes(10);
    private const int MaxFailed = 5;
    private readonly SystemDbFactory _dbf;
    private readonly PasswordHasher<Customer> _hasher = new();

    public CustomerAccountService(SystemDbFactory dbf) => _dbf = dbf;

    public static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    /// <summary>Nhân viên cấp mã kích hoạt một lần (hiện QR/link cho khách). Trả mã thô.</summary>
    public static string IssueActivation(Customer c)
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        c.KichHoatTokenHash = HashToken(token);
        c.KichHoatHetHan = DateTime.Now.Add(ActivationLifetime);
        return token;
    }

    /// <summary>Cấp mã đặt mật khẩu cho khách đã xác minh qua OTP Zalo (kích hoạt / quên mật khẩu).</summary>
    public async Task<string?> IssueActivationAsync(int customerId)
    {
        await using var db = _dbf.Create();
        var c = await db.Customers.FirstOrDefaultAsync(x => x.Id == customerId && x.DangHoatDong);
        if (c == null) return null;
        var token = IssueActivation(c);
        await db.SaveChangesAsync();
        return token;
    }

    public async Task<Customer?> FindByActivationAsync(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        var hash = HashToken(token);
        await using var db = _dbf.Create();
        var c = await db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.KichHoatTokenHash == hash);
        return c != null && c.KichHoatHetHan > DateTime.Now && c.DangHoatDong ? c : null;
    }

    public async Task<ServiceResult<Customer>> ActivateAsync(string token, string password)
    {
        if (password.Length < 6 || !password.Any(char.IsDigit))
            return ServiceResult<Customer>.Fail("Mật khẩu phải có ít nhất 6 ký tự và có chữ số.");
        var hash = HashToken(token);
        await using var db = _dbf.Create();
        var c = await db.Customers.FirstOrDefaultAsync(x => x.KichHoatTokenHash == hash);
        if (c == null || c.KichHoatHetHan <= DateTime.Now || !c.DangHoatDong)
            return ServiceResult<Customer>.Fail("Mã kích hoạt đã hết hạn. Vui lòng nhờ nhân viên tại trạm cấp lại.");
        c.MatKhauHash = _hasher.HashPassword(c, password);
        c.KichHoatLuc ??= DateTime.Now;
        c.KichHoatTokenHash = null;
        c.KichHoatHetHan = null;
        c.SoLanSaiMatKhau = 0;
        c.KhoaDen = null;
        c.BaoMatStamp = Guid.NewGuid().ToString("N");
        await db.SaveChangesAsync();
        return ServiceResult<Customer>.Success(c);
    }

    public async Task<ServiceResult<Customer>> LoginAsync(string phone, string password)
    {
        const string wrong = "Số điện thoại hoặc mật khẩu không đúng.";
        await using var db = _dbf.Create();
        var c = await db.Customers.FirstOrDefaultAsync(x => x.SoDienThoai == phone);
        if (c == null) return ServiceResult<Customer>.Fail(wrong);
        if (!c.DangHoatDong) return ServiceResult<Customer>.Fail("Tài khoản đang bị khóa. Vui lòng liên hệ nhân viên tại trạm.");
        if (!c.DaKichHoat)
            return ServiceResult<Customer>.Fail("Tài khoản chưa có mật khẩu. Bấm \"Đăng nhập bằng mã Zalo\" bên dưới, hoặc nhờ nhân viên tại trạm bấm \"Kích hoạt\" để đặt mật khẩu.");
        if (c.KhoaDen > DateTime.Now)
            return ServiceResult<Customer>.Fail("Nhập sai quá nhiều lần. Vui lòng thử lại sau 10 phút.");

        if (_hasher.VerifyHashedPassword(c, c.MatKhauHash!, password) == PasswordVerificationResult.Failed)
        {
            c.SoLanSaiMatKhau++;
            if (c.SoLanSaiMatKhau >= MaxFailed)
            {
                c.KhoaDen = DateTime.Now.AddMinutes(10);
                c.SoLanSaiMatKhau = 0;
            }
            await db.SaveChangesAsync();
            return ServiceResult<Customer>.Fail(wrong);
        }
        c.SoLanSaiMatKhau = 0;
        c.KhoaDen = null;
        await db.SaveChangesAsync();
        return ServiceResult<Customer>.Success(c);
    }

    public async Task<bool> StampValidAsync(int customerId, string? stamp)
    {
        await using var db = _dbf.Create();
        return await db.Customers.AnyAsync(c => c.Id == customerId && c.DangHoatDong && c.BaoMatStamp == stamp);
    }

    public async Task<List<WalletInfo>> GetWalletsAsync(int customerId)
    {
        await using var db = _dbf.Create();
        var balances = await db.PointLedgers.Where(l => l.CustomerId == customerId)
            .GroupBy(l => l.TenantId).Select(g => new { g.Key, Sum = g.Sum(x => x.SoDiem) }).ToListAsync();
        var pending = await db.PointClaims
            .Where(c => c.CustomerId == customerId && (c.TrangThai == ClaimStatus.ChoDoiSoat || c.TrangThai == ClaimStatus.CanXemLai))
            .GroupBy(c => c.TenantId).Select(g => new { g.Key, Sum = g.Sum(x => x.DiemDuKien) }).ToListAsync();
        var tenantIds = balances.Select(b => b.Key).Union(pending.Select(p => p.Key)).ToList();
        var tenants = await db.Tenants.Where(t => tenantIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id);
        return tenantIds.Where(tenants.ContainsKey).Select(t => new WalletInfo
        {
            TenantId = t,
            TenChuDauTu = tenants[t].Ten,
            ChuDauTuHoatDong = tenants[t].DangHoatDong,
            SoDu = balances.FirstOrDefault(b => b.Key == t)?.Sum ?? 0,
            DiemCho = pending.FirstOrDefault(p => p.Key == t)?.Sum ?? 0,
        }).OrderByDescending(w => w.SoDu).ToList();
    }
}

/// <summary>Đổi điểm lấy mã khuyến mãi, nhân viên xác nhận dùng mã, hết hạn tự hoàn điểm.</summary>
public sealed class RedemptionService
{
    private readonly SystemDbFactory _dbf;

    public RedemptionService(SystemDbFactory dbf) => _dbf = dbf;

    /// <param name="quaZaloDaXacMinh">
    /// Khách đổi trên Zalo OA bằng Zalo ĐÃ liên kết từ nguồn xác minh (Zalo chia sẻ SĐT / mã LK từ trang đã đăng nhập)
    /// — coi như đã đăng nhập nên không cần mật khẩu web. KHÔNG truyền true cho SĐT khách tự gõ (SoDienThoaiTam).
    /// </param>
    public async Task<ServiceResult<Redemption>> RedeemAsync(int customerId, int rewardId, CancellationToken ct = default, bool quaZaloDaXacMinh = false)
    {
        try
        {
            return await RedeemCoreAsync(customerId, rewardId, quaZaloDaXacMinh, ct);
        }
        catch (Exception ex) when (ex is DbUpdateException || ex.GetType().Name == "SqlException")
        {
            // Hai lần đổi cùng lúc: SQL Server hủy một giao dịch (deadlock) — không trừ điểm, khách thử lại.
            return ServiceResult<Redemption>.Fail("Hệ thống đang xử lý một yêu cầu khác của bạn. Vui lòng thử lại sau vài giây.");
        }
    }

    private async Task<ServiceResult<Redemption>> RedeemCoreAsync(int customerId, int rewardId, bool quaZalo, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == customerId, ct);
        if (customer is not { DangHoatDong: true })
            return ServiceResult<Redemption>.Fail("Tài khoản đang bị khóa. Vui lòng liên hệ nhân viên tại trạm.");
        if (!quaZalo && !customer.DaKichHoat)
            return ServiceResult<Redemption>.Fail("Tài khoản chưa kích hoạt.");

        // Serializable: hai lần đổi cùng lúc không thể cùng thấy đủ điểm (CSDL ảo khi kiểm thử không có giao dịch).
        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct)
            : null;
        var reward = await db.Rewards.FirstOrDefaultAsync(r => r.Id == rewardId, ct);
        if (reward is not { DangMo: true }) return ServiceResult<Redemption>.Fail("Quà này hiện không còn mở đổi.");
        if (reward.SoLuongCon is <= 0) return ServiceResult<Redemption>.Fail("Quà này đã hết.");
        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == reward.TenantId, ct);
        if (tenant is not { DangHoatDong: true } || !TenantModules.IsEnabled(tenant, SourceModule.PartnerRedeem))
            return ServiceResult<Redemption>.Fail("Trạm tạm ngưng đổi quà. Điểm của bạn vẫn được giữ nguyên.");

        var balance = await PointBook.BalanceAsync(db, customerId, reward.TenantId, ct);
        if (balance < reward.SoDiem)
            return ServiceResult<Redemption>.Fail($"Bạn có {balance:N0} điểm, cần {reward.SoDiem:N0} điểm để đổi quà này.");

        var code = RedemptionCode.New();
        while (await db.Redemptions.AnyAsync(r => r.MaKhuyenMai == code, ct)) code = RedemptionCode.New();

        var red = new Redemption
        {
            TenantId = reward.TenantId,
            CustomerId = customerId,
            RewardId = reward.Id,
            TenQua = reward.Ten,
            SoDiem = reward.SoDiem,
            MaKhuyenMai = code,
            HetHan = DateTime.Today.AddDays(reward.SoNgayHieuLuc + 1).AddSeconds(-1),
        };
        db.Redemptions.Add(red);
        if (reward.SoLuongCon != null) reward.SoLuongCon--;
        await db.SaveChangesAsync(ct);

        db.PointLedgers.Add(new PointLedger
        {
            TenantId = reward.TenantId, CustomerId = customerId, Loai = LedgerType.Tru, SoDiem = -reward.SoDiem,
            SourceModule = SourceModule.PartnerRedeem, ReferenceId = red.Id.ToString(),
            RedemptionId = red.Id, GhiChu = $"Đổi quà: {reward.Ten}", NguoiTaoTen = quaZalo ? "Khách hàng (Zalo)" : "Khách hàng",
        });
        await db.SaveChangesAsync(ct);
        if (tx != null) await tx.CommitAsync(ct);
        return ServiceResult<Redemption>.Success(red);
    }

    /// <summary>Khách tự hủy mã chưa dùng — hoàn điểm.</summary>
    public async Task<ServiceResult<Redemption>> CancelAsync(int customerId, long redemptionId, CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var red = await db.Redemptions.FirstOrDefaultAsync(r => r.Id == redemptionId && r.CustomerId == customerId, ct);
        if (red == null) return ServiceResult<Redemption>.Fail("Không tìm thấy mã.");
        if (red.TrangThai != RedemptionStatus.ChuaDung) return ServiceResult<Redemption>.Fail("Mã này không còn hủy được.");
        Refund(db, red, RedemptionStatus.Huy, "Khách hủy mã");
        await db.SaveChangesAsync(ct);
        return ServiceResult<Redemption>.Success(red);
    }

    /// <summary>Mã quá hạn chưa dùng → hết hạn + hoàn điểm. Gọi trước khi hiển thị / xác nhận mã.</summary>
    public static async Task<int> ExpireOverdueAsync(AppDbContext db, int? customerId = null, CancellationToken ct = default)
    {
        var now = DateTime.Now;
        var q = db.Redemptions.Where(r => r.TrangThai == RedemptionStatus.ChuaDung && r.HetHan < now);
        if (customerId != null) q = q.Where(r => r.CustomerId == customerId);
        var overdue = await q.ToListAsync(ct);
        foreach (var r in overdue) Refund(db, r, RedemptionStatus.HetHan, "Mã hết hạn chưa dùng");
        if (overdue.Count > 0) await db.SaveChangesAsync(ct);
        return overdue.Count;
    }

    private static void Refund(AppDbContext db, Redemption r, RedemptionStatus status, string note)
    {
        r.TrangThai = status;
        r.PhienBan = Guid.NewGuid();
        db.PointLedgers.Add(new PointLedger
        {
            TenantId = r.TenantId, CustomerId = r.CustomerId, Loai = LedgerType.Hoan, SoDiem = r.SoDiem,
            SourceModule = SourceModule.PartnerRedeem, ReferenceId = r.Id.ToString(),
            RedemptionId = r.Id, GhiChu = $"{note}: {r.TenQua}", NguoiTaoTen = "Hệ thống",
        });
    }

    /// <summary>Nhân viên xác nhận khách đã dùng mã (db theo ngữ cảnh chủ đầu tư — mã chủ đầu tư khác không thấy).</summary>
    public static async Task<ServiceResult<Redemption>> UseAsync(AppDbContext db, long redemptionId, int stationId, string? userId, string? userName, CancellationToken ct = default)
    {
        await ExpireOverdueAsync(db, null, ct);
        var red = await db.Redemptions.FirstOrDefaultAsync(r => r.Id == redemptionId, ct);
        if (red == null) return ServiceResult<Redemption>.Fail("Không tìm thấy mã khuyến mãi.");
        switch (red.TrangThai)
        {
            case RedemptionStatus.DaDung:
                return ServiceResult<Redemption>.Fail($"Mã đã được dùng lúc {red.DungLuc:dd/MM/yyyy HH:mm}.");
            case RedemptionStatus.HetHan:
                return ServiceResult<Redemption>.Fail("Mã đã hết hạn (điểm đã hoàn cho khách).");
            case RedemptionStatus.Huy:
                return ServiceResult<Redemption>.Fail("Mã đã bị hủy.");
        }
        red.TrangThai = RedemptionStatus.DaDung;
        red.PhienBan = Guid.NewGuid();
        red.DungLuc = DateTime.Now;
        red.StationIdDung = stationId;
        red.NhanVienXacNhanId = userId;
        red.NhanVienXacNhanTen = userName;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ServiceResult<Redemption>.Fail("Mã vừa được xử lý ở nơi khác, vui lòng kiểm tra lại.");
        }
        return ServiceResult<Redemption>.Success(red);
    }
}
