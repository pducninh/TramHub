using EVStation.Core.Shared;
using EVStation.Core.Shared.Wallet;
using EVStation.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EVStation.Infrastructure.Shared.Wallet;

/// <summary>
/// Phép tính ví trên một <see cref="AppDbContext"/> có sẵn (không mở giao dịch) — dùng khi bút toán phải nằm CHUNG
/// giao dịch với dữ liệu nghiệp vụ của module (VD tạo mã khuyến mãi + trừ điểm). Module khác gọi <see cref="IWalletService"/>.
/// NƠI DUY NHẤT thêm bút toán vào sổ cái (kiểm thử kiến trúc chặn <c>PointLedgers.Add</c> ở nơi khác).
/// </summary>
public static class WalletLedger
{
    /// <summary>Tổng sổ cái của ví (khách × chủ đầu tư).</summary>
    public static Task<int> BalanceAsync(AppDbContext db, int customerId, int tenantId, CancellationToken ct = default) =>
        db.PointLedgers.Where(l => l.CustomerId == customerId && l.TenantId == tenantId).SumAsync(l => l.SoDiem, ct);

    /// <summary>Điểm đang tạm giữ còn hạn.</summary>
    public static Task<int> HeldAsync(AppDbContext db, int customerId, int tenantId, DateTime now, CancellationToken ct = default) =>
        db.PointHolds.Where(h => h.CustomerId == customerId && h.TenantId == tenantId
                                 && h.TrangThai == HoldStatus.DangGiu && h.HetHanLuc > now)
            .SumAsync(h => h.SoDiem, ct);

    /// <summary>Điểm khả dụng tính tới lúc này.</summary>
    public static Task<int> AvailableAsync(AppDbContext db, int customerId, int tenantId, CancellationToken ct = default) =>
        AvailableAsync(db, customerId, tenantId, DateTime.Now, ct);

    /// <summary>Điểm khả dụng = số dư − điểm đang tạm giữ còn hạn. Mọi kiểm tra "đủ điểm" phải dùng số này.</summary>
    public static async Task<int> AvailableAsync(AppDbContext db, int customerId, int tenantId, DateTime now, CancellationToken ct = default) =>
        await BalanceAsync(db, customerId, tenantId, ct) - await HeldAsync(db, customerId, tenantId, now, ct);

    /// <summary>Mã tham chiếu cho bút toán điều chỉnh tay (mỗi lần điều chỉnh là một nghiệp vụ riêng).</summary>
    public static string NewAdjustmentReference() => "DC-" + Guid.NewGuid().ToString("N");

    /// <summary>
    /// Thêm một bút toán (chưa lưu). <paramref name="points"/> có dấu: cộng dương, trừ âm.
    /// (module, referenceId, loai) là duy nhất — CSDL từ chối bút toán thứ hai cho cùng nghiệp vụ.
    /// </summary>
    public static PointLedger Add(AppDbContext db, int tenantId, int customerId, LedgerType loai, int points,
        SourceModule module, string referenceId, string? ghiChu, string? nguoiTaoTen, DateTime now, string? nguoiTaoId = null)
    {
        if (string.IsNullOrWhiteSpace(referenceId) || referenceId.Length > SourceModules.ReferenceMaxLength)
            throw new ArgumentException("Bút toán điểm phải có mã tham chiếu hợp lệ.", nameof(referenceId));
        var entry = new PointLedger
        {
            TenantId = tenantId,
            CustomerId = customerId,
            Loai = loai,
            SoDiem = points,
            SourceModule = module,
            ReferenceId = referenceId,
            GhiChu = ghiChu,
            NguoiTaoId = nguoiTaoId,
            NguoiTaoTen = nguoiTaoTen ?? "Hệ thống",
            ThoiGian = now,
            HetHanLuc = points > 0 && loai is LedgerType.Cong or LedgerType.DieuChinh ? now.AddMonths(WalletRules.HanDiemThang) : null,
        };
        db.PointLedgers.Add(entry);
        return entry;
    }
}

/// <summary>Ví điểm dùng chung — xem <see cref="IWalletService"/>. Chạy bằng ngữ cảnh hệ thống, TỰ kiểm khách / chủ đầu tư / module.</summary>
public sealed class WalletService : IWalletService
{
    public static readonly TimeSpan MinHold = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan MaxHold = TimeSpan.FromMinutes(30);

    private readonly SystemDbFactory _dbf;
    private readonly TimeProvider _clock;

    public WalletService(SystemDbFactory dbf, TimeProvider clock)
    {
        _dbf = dbf;
        _clock = clock;
    }

    private DateTime Now => _clock.GetLocalNow().DateTime;

    public async Task<int> GetAvailableAsync(int customerId, int tenantId, CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        return await WalletLedger.AvailableAsync(db, customerId, tenantId, Now, ct);
    }

    public Task<WalletResult> EarnAsync(int customerId, int tenantId, int points, SourceModule module, string referenceId,
        string? ghiChu = null, string? nguoiTaoTen = null, CancellationToken ct = default) =>
        InTransactionAsync(async db =>
        {
            if (Validate(points, referenceId) is { } bad) return bad;
            if (await FindLedgerAsync(db, module, referenceId, LedgerType.Cong, ct) is { } dup)
                return dup.CustomerId == customerId && dup.TenantId == tenantId && dup.SoDiem == points
                    ? WalletResult.Success(dup.Id, duplicate: true)
                    : WalletResult.Fail("Mã tham chiếu này đã được cộng điểm với thông tin khác.");
            if (await CheckAsync(db, customerId, tenantId, module, ct) is { } fail) return fail;
            var e = WalletLedger.Add(db, tenantId, customerId, LedgerType.Cong, points, module, referenceId, ghiChu, nguoiTaoTen, Now);
            await db.SaveChangesAsync(ct);
            return WalletResult.Success(e.Id);
        }, ct);

    public Task<WalletResult> DeductAsync(int customerId, int tenantId, int points, SourceModule module, string referenceId,
        string? ghiChu = null, string? nguoiTaoTen = null, CancellationToken ct = default) =>
        InTransactionAsync(async db =>
        {
            if (Validate(points, referenceId) is { } bad) return bad;
            if (await FindLedgerAsync(db, module, referenceId, LedgerType.Tru, ct) is { } dup)
                return dup.CustomerId == customerId && dup.TenantId == tenantId && dup.SoDiem == -points
                    ? WalletResult.Success(dup.Id, duplicate: true)
                    : WalletResult.Fail("Mã tham chiếu này đã được trừ điểm với thông tin khác.");
            if (await CheckAsync(db, customerId, tenantId, module, ct) is { } fail) return fail;
            if (await NotEnoughAsync(db, customerId, tenantId, points, ct) is { } thieu) return thieu;
            var e = WalletLedger.Add(db, tenantId, customerId, LedgerType.Tru, -points, module, referenceId, ghiChu, nguoiTaoTen, Now);
            await db.SaveChangesAsync(ct);
            return WalletResult.Success(e.Id);
        }, ct);

    public Task<WalletResult> HoldAsync(int customerId, int tenantId, int points, SourceModule module, string referenceId,
        TimeSpan timeout, string? ghiChu = null, CancellationToken ct = default) =>
        InTransactionAsync(async db =>
        {
            if (Validate(points, referenceId) is { } bad) return bad;
            if (timeout < MinHold || timeout > MaxHold) return WalletResult.Fail("Thời gian tạm giữ không hợp lệ.");
            var now = Now;
            var dup = await db.PointHolds.FirstOrDefaultAsync(h => h.SourceModule == module && h.ReferenceId == referenceId, ct);
            if (dup != null)
            {
                if (dup.CustomerId != customerId || dup.TenantId != tenantId || dup.SoDiem != points)
                    return WalletResult.Fail("Mã tham chiếu này đã được dùng để tạm giữ điểm khác.");
                if (dup.TrangThai == HoldStatus.DaChot || (dup.TrangThai == HoldStatus.DangGiu && dup.HetHanLuc > now))
                    return WalletResult.Success(dup.Id, duplicate: true);
                return WalletResult.Fail("Lượt tạm giữ này đã kết thúc. Vui lòng tạo lượt mới.");
            }
            if (await CheckAsync(db, customerId, tenantId, module, ct) is { } fail) return fail;
            if (await NotEnoughAsync(db, customerId, tenantId, points, ct) is { } thieu) return thieu;
            var hold = new PointHold
            {
                TenantId = tenantId, CustomerId = customerId, SoDiem = points, SourceModule = module, ReferenceId = referenceId,
                TrangThai = HoldStatus.DangGiu, TaoLuc = now, HetHanLuc = now.Add(timeout), GhiChu = ghiChu,
            };
            db.PointHolds.Add(hold);
            await db.SaveChangesAsync(ct);
            return WalletResult.Success(hold.Id);
        }, ct);

    public Task<WalletResult> CommitAsync(long holdId, CancellationToken ct = default) =>
        InTransactionAsync(async db =>
        {
            var hold = await db.PointHolds.FirstOrDefaultAsync(h => h.Id == holdId, ct);
            if (hold == null) return WalletResult.Fail("Không tìm thấy lượt tạm giữ điểm.");
            var now = Now;
            switch (hold.TrangThai)
            {
                case HoldStatus.DaChot:
                    return WalletResult.Success(hold.LedgerId!.Value, duplicate: true); // ACK gửi lặp
                case HoldStatus.DaTra:
                case HoldStatus.HetHan:
                    return WalletResult.Fail("Lượt tạm giữ đã kết thúc, điểm đã được trả lại cho khách.");
            }
            if (hold.HetHanLuc <= now) // điểm khả dụng đã tự bỏ qua tạm giữ này; ReleaseExpiredAsync sẽ đánh dấu
                return WalletResult.Fail("Quá thời gian chờ xác nhận, điểm đã được trả lại cho khách.");
            var e = WalletLedger.Add(db, hold.TenantId, hold.CustomerId, LedgerType.Tru, -hold.SoDiem, hold.SourceModule, hold.ReferenceId,
                hold.GhiChu ?? SourceModules.Label(hold.SourceModule), "Hệ thống", now);
            await db.SaveChangesAsync(ct);
            hold.TrangThai = HoldStatus.DaChot;
            hold.XuLyLuc = now;
            hold.LedgerId = e.Id;
            await db.SaveChangesAsync(ct);
            return WalletResult.Success(e.Id);
        }, ct);

    public Task<WalletResult> ReleaseAsync(long holdId, string lyDo, CancellationToken ct = default) =>
        InTransactionAsync(async db =>
        {
            var hold = await db.PointHolds.FirstOrDefaultAsync(h => h.Id == holdId, ct);
            if (hold == null) return WalletResult.Fail("Không tìm thấy lượt tạm giữ điểm.");
            if (hold.TrangThai == HoldStatus.DaChot)
                return WalletResult.Fail("Điểm đã bị trừ chính thức — dùng hoàn điểm thay vì trả tạm giữ.");
            if (hold.TrangThai is HoldStatus.DaTra or HoldStatus.HetHan) return WalletResult.Success(hold.Id, duplicate: true);
            hold.TrangThai = HoldStatus.DaTra;
            hold.XuLyLuc = Now;
            hold.GhiChu = Cut(string.IsNullOrWhiteSpace(hold.GhiChu) ? lyDo : $"{hold.GhiChu} — {lyDo}", 500);
            await db.SaveChangesAsync(ct);
            return WalletResult.Success(hold.Id);
        }, ct);

    public async Task<int> ReleaseExpiredAsync(CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var now = Now;
        var expired = await db.PointHolds.Where(h => h.TrangThai == HoldStatus.DangGiu && h.HetHanLuc <= now).Take(500).ToListAsync(ct);
        foreach (var h in expired)
        {
            h.TrangThai = HoldStatus.HetHan;
            h.XuLyLuc = now;
        }
        await db.SaveChangesAsync(ct);
        return expired.Count;
    }

    // ------------------------------------------------------------------ tiện ích

    private static WalletResult? Validate(int points, string referenceId)
    {
        if (points <= 0) return WalletResult.Fail("Số điểm phải lớn hơn 0.");
        if (string.IsNullOrWhiteSpace(referenceId) || referenceId.Length > SourceModules.ReferenceMaxLength)
            return WalletResult.Fail("Thiếu mã tham chiếu hợp lệ.");
        return null;
    }

    private static Task<PointLedger?> FindLedgerAsync(AppDbContext db, SourceModule module, string referenceId, LedgerType loai, CancellationToken ct) =>
        db.PointLedgers.FirstOrDefaultAsync(l => l.SourceModule == module && l.ReferenceId == referenceId && l.Loai == loai, ct);

    private static async Task<WalletResult?> CheckAsync(AppDbContext db, int customerId, int tenantId, SourceModule module, CancellationToken ct)
    {
        var customerActive = await db.Customers.Where(c => c.Id == customerId).Select(c => (bool?)c.DangHoatDong).FirstOrDefaultAsync(ct);
        if (customerActive == null) return WalletResult.Fail("Không tìm thấy khách hàng.");
        if (customerActive == false) return WalletResult.Fail("Tài khoản khách đang bị khóa.");
        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        if (tenant is not { DangHoatDong: true }) return WalletResult.Fail("Trạm đang tạm ngưng dịch vụ.");
        if (!TenantModules.IsEnabled(tenant, module)) return WalletResult.Fail(TenantModules.DisabledMessage(module));
        return null;
    }

    private async Task<WalletResult?> NotEnoughAsync(AppDbContext db, int customerId, int tenantId, int points, CancellationToken ct)
    {
        var available = await WalletLedger.AvailableAsync(db, customerId, tenantId, Now, ct);
        return available < points ? WalletResult.Fail($"Bạn có {available:N0} điểm, cần {points:N0} điểm.") : null;
    }

    /// <summary>Serializable: hai thao tác cùng lúc không thể cùng thấy đủ điểm (CSDL ảo khi kiểm thử không có giao dịch).</summary>
    private async Task<WalletResult> InTransactionAsync(Func<AppDbContext, Task<WalletResult>> work, CancellationToken ct)
    {
        try
        {
            await using var db = _dbf.Create();
            await using var tx = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct)
                : null;
            var result = await work(db);
            if (tx != null)
            {
                if (result.Ok) await tx.CommitAsync(ct);
                else await tx.RollbackAsync(ct);
            }
            return result;
        }
        catch (Exception ex) when (ex is DbUpdateException || ex.GetType().Name == "SqlException")
        {
            // Deadlock / trùng chỉ mục khi hai yêu cầu cùng lúc — không ghi gì, bên gọi thử lại.
            return WalletResult.Fail("Hệ thống đang xử lý một yêu cầu khác. Vui lòng thử lại sau vài giây.");
        }
    }

    private static string Cut(string s, int n) => s.Length > n ? s[..n] : s;
}
