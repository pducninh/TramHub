using Microsoft.EntityFrameworkCore;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;

namespace TramHub.Infrastructure.Shared.Wallet;

/// <summary>
/// Ví TIỀN khách nạp trước (khách × chủ đầu tư) — nơi DUY NHẤT ghi <c>MoneyLedgers</c> / <c>MoneyHolds</c>.
/// Giao dịch Serializable, lũy đẳng theo (chủ đầu tư, mã tham chiếu, loại). Khả dụng = tổng sổ cái − tiền tạm giữ còn hạn.
/// Doanh thu KHÔNG tính ở đây: tiền nạp là tiền trạm giữ hộ khách, chỉ thành doanh thu khi lượt dịch vụ chạy.
/// </summary>
public sealed class MoneyWallet
{
    private readonly SystemDbFactory _dbf;
    private readonly TimeProvider _clock;

    public MoneyWallet(SystemDbFactory dbf, TimeProvider clock)
    {
        _dbf = dbf;
        _clock = clock;
    }

    private DateTime Now => _clock.GetLocalNow().DateTime;

    public static async Task<decimal> BalanceAsync(AppDbContext db, int customerId, int tenantId, CancellationToken ct = default) =>
        await db.MoneyLedgers.Where(l => l.CustomerId == customerId && l.TenantId == tenantId).SumAsync(l => (decimal?)l.SoTien, ct) ?? 0;

    public static async Task<decimal> AvailableAsync(AppDbContext db, int customerId, int tenantId, DateTime now, CancellationToken ct = default) =>
        await BalanceAsync(db, customerId, tenantId, ct)
        - (await db.MoneyHolds.Where(h => h.CustomerId == customerId && h.TenantId == tenantId && h.TrangThai == HoldStatus.DangGiu && h.HetHanLuc > now)
            .SumAsync(h => (decimal?)h.SoTien, ct) ?? 0);

    // ------------------------------------------------------------------ nạp / rút

    /// <summary>Nạp tại quầy, hoặc chủ trạm xác nhận chuyển khoản. <paramref name="ma"/> sinh lúc mở trang nên bấm hai lần chỉ nạp một lần.</summary>
    public Task<WalletResult> TopUpAsync(int customerId, int tenantId, decimal soTien, MoneyMethod hinhThuc, string ma,
        string? nguoiThuId, string? nguoiThu, CancellationToken ct = default) =>
        InTransactionAsync(async db =>
        {
            if (string.IsNullOrWhiteSpace(ma) || ma.Length > 40) return WalletResult.Fail("Thiếu mã lần nạp. Vui lòng tải lại trang.");
            if (await FindAsync(db, tenantId, ma, MoneyEntryType.Nap, ct) is { } dup)
                return dup.CustomerId == customerId && dup.SoTien == soTien
                    ? WalletResult.Success(dup.Id, duplicate: true)
                    : WalletResult.Fail("Lần nạp này đã được ghi với thông tin khác. Vui lòng tải lại trang.");
            var yeuCau = await db.MoneyTopUps.FirstOrDefaultAsync(t => t.TenantId == tenantId && t.Ma == ma, ct);
            if (yeuCau == null)
            {
                var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
                if (tenant == null || !MoneyWalletRules.ChoNap(tenant, Now)) return WalletResult.Fail("Trạm chưa nhận nạp tiền vào ví.");
                if (await LockedAsync(db, customerId, ct) is { } khoa) return khoa;
                if (MoneyWalletRules.KiemTraNap(soTien, await BalanceAsync(db, customerId, tenantId, ct)) is { } loi) return WalletResult.Fail(loi);
            }
            // Khách đã tạo mã và chuyển khoản: hạn mức đã kiểm lúc tạo mã, tiền đã về thì phải ghi được.
            else if (yeuCau.CustomerId != customerId || yeuCau.SoTien != soTien) return WalletResult.Fail("Thông tin lần nạp không khớp. Vui lòng tải lại trang.");
            var e = Add(db, tenantId, customerId, MoneyEntryType.Nap, soTien, ma, Now, hinhThuc, nguoiThuId, nguoiThu);
            if (yeuCau != null)
            {
                yeuCau.TrangThai = MoneyTopUpStatus.DaNap;
                yeuCau.XuLyLuc = Now;
            }
            await db.SaveChangesAsync(ct);
            return WalletResult.Success(e.Id);
        }, ct);

    /// <summary>
    /// Ngân hàng báo tiền về theo mã nạp — thêm bút toán vào <paramref name="db"/> (KHÔNG lưu) để chung giao dịch với bản ghi tiền về.
    /// Cộng đúng số tiền thật nhận, kể cả mã đã hủy hoặc vượt hạn mức: tiền đã vào tài khoản trạm thì phải có trong ví khách.
    /// </summary>
    /// <returns>Bút toán vừa thêm; null = chủ trạm đã xác nhận tay lần nạp này trước đó.</returns>
    public static MoneyLedger? AddBankTopUp(AppDbContext db, MoneyTopUp yeuCau, decimal soTien, string maGiaoDich, DateTime now)
    {
        var lanDau = yeuCau.NganHangBaoLuc == null;
        yeuCau.NganHangBaoLuc ??= now;
        if (yeuCau.TrangThai == MoneyTopUpStatus.DaNap && lanDau) return null;
        // Khách dùng lại mã cũ để chuyển thêm: lần sau tham chiếu theo mã giao dịch ngân hàng.
        var e = Add(db, yeuCau.TenantId, yeuCau.CustomerId, MoneyEntryType.Nap, soTien, lanDau ? yeuCau.Ma : maGiaoDich, now,
            MoneyMethod.ChuyenKhoan, null, "Tự khớp chuyển khoản");
        yeuCau.TrangThai = MoneyTopUpStatus.DaNap;
        yeuCau.XuLyLuc ??= now;
        return e;
    }

    /// <summary>Chủ trạm trả lại tiền cho khách (dừng dùng ví, xóa tài khoản…).</summary>
    public Task<WalletResult> WithdrawAsync(int customerId, int tenantId, decimal soTien, MoneyMethod hinhThuc, string ma, string lyDo,
        string? nguoi, CancellationToken ct = default) =>
        InTransactionAsync(async db =>
        {
            if (soTien <= 0 || soTien != Math.Truncate(soTien)) return WalletResult.Fail("Số tiền trả lại chưa đúng.");
            if (string.IsNullOrWhiteSpace(lyDo)) return WalletResult.Fail("Vui lòng ghi lý do trả lại tiền.");
            if (string.IsNullOrWhiteSpace(ma) || ma.Length > 40) return WalletResult.Fail("Vui lòng tải lại trang.");
            if (await FindAsync(db, tenantId, ma, MoneyEntryType.RutTien, ct) is { } dup)
                return dup.CustomerId == customerId && dup.SoTien == -soTien
                    ? WalletResult.Success(dup.Id, duplicate: true)
                    : WalletResult.Fail("Lần trả tiền này đã được ghi với số khác. Vui lòng tải lại trang.");
            if (await NotEnoughAsync(db, customerId, tenantId, soTien, ct) is { } thieu) return thieu;
            var e = Add(db, tenantId, customerId, MoneyEntryType.RutTien, -soTien, ma, Now, hinhThuc, null, nguoi, lyDo);
            await db.SaveChangesAsync(ct);
            return WalletResult.Success(e.Id);
        }, ct);

    /// <summary>Hủy lần nạp tiền mặt ghi nhầm — chỉ khi chưa chốt ca và khách chưa tiêu số tiền đó.</summary>
    public Task<WalletResult> VoidTopUpAsync(int tenantId, long ledgerId, string? nguoi, CancellationToken ct = default) =>
        InTransactionAsync(async db =>
        {
            var nap = await db.MoneyLedgers.FirstOrDefaultAsync(l => l.Id == ledgerId && l.TenantId == tenantId && l.Loai == MoneyEntryType.Nap, ct);
            if (nap == null) return WalletResult.Fail("Không tìm thấy lần nạp.");
            if (nap.HinhThuc != MoneyMethod.TienMat || nap.ChotCaId != null)
                return WalletResult.Fail("Chỉ hủy được lần nạp tiền mặt chưa chốt ca. Trường hợp khác hãy dùng \"Trả lại tiền\".");
            if (await FindAsync(db, tenantId, nap.ReferenceId, MoneyEntryType.HuyNap, ct) is { } daHuy) return WalletResult.Success(daHuy.Id, duplicate: true);
            if (await NotEnoughAsync(db, nap.CustomerId, tenantId, nap.SoTien, ct) != null)
                return WalletResult.Fail("Khách đã dùng một phần số tiền này nên không hủy được.");
            var e = Add(db, tenantId, nap.CustomerId, MoneyEntryType.HuyNap, -nap.SoTien, nap.ReferenceId, Now, nap.HinhThuc, null, nguoi);
            await db.SaveChangesAsync(ct);
            return WalletResult.Success(e.Id);
        }, ct);

    /// <summary>Khách tự tạo mã nạp chuyển khoản; mã cũ chưa trả của khách ở trạm này được thay thế.</summary>
    public async Task<ServiceResult<MoneyTopUp>> RequestTopUpAsync(int customerId, int tenantId, decimal soTien, CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var now = Now;
        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        if (tenant == null || !MoneyWalletRules.ChoNap(tenant, now)) return ServiceResult<MoneyTopUp>.Fail("Trạm chưa nhận nạp tiền vào ví.");
        if (MoneyWalletRules.KiemTraNap(soTien, await BalanceAsync(db, customerId, tenantId, ct)) is { } loi) return ServiceResult<MoneyTopUp>.Fail(loi);
        foreach (var cu in await db.MoneyTopUps.Where(t => t.TenantId == tenantId && t.CustomerId == customerId && t.TrangThai == MoneyTopUpStatus.ChoTien).ToListAsync(ct))
        {
            if (cu.SoTien == soTien) return ServiceResult<MoneyTopUp>.Success(cu); // bấm lại cùng số tiền: dùng tiếp mã cũ
            cu.TrangThai = MoneyTopUpStatus.DaHuy;
            cu.XuLyLuc = now;
        }
        var moi = new MoneyTopUp { TenantId = tenantId, CustomerId = customerId, Ma = MoneyWalletRules.NewCode(), SoTien = soTien, TaoLuc = now };
        db.MoneyTopUps.Add(moi);
        await db.SaveChangesAsync(ct);
        return ServiceResult<MoneyTopUp>.Success(moi);
    }

    // ------------------------------------------------------------------ trả tiền dịch vụ: giữ → chốt / trả

    public Task<WalletResult> HoldAsync(int customerId, int tenantId, decimal soTien, string referenceId, TimeSpan timeout, string? ghiChu,
        CancellationToken ct = default) =>
        InTransactionAsync(async db =>
        {
            if (soTien <= 0) return WalletResult.Fail("Số tiền chưa đúng.");
            if (await db.MoneyHolds.AnyAsync(h => h.TenantId == tenantId && h.ReferenceId == referenceId, ct))
                return WalletResult.Fail("Lượt này đã được tạm giữ tiền. Vui lòng tạo lượt mới.");
            if (await LockedAsync(db, customerId, ct) is { } khoa) return khoa;
            if (await NotEnoughAsync(db, customerId, tenantId, soTien, ct) is { } thieu) return thieu;
            var now = Now;
            var h = new MoneyHold
            {
                TenantId = tenantId, CustomerId = customerId, SoTien = soTien, ReferenceId = referenceId, TrangThai = HoldStatus.DangGiu,
                TaoLuc = now, HetHanLuc = now.Add(timeout), GhiChu = Cut(ghiChu, 300),
            };
            db.MoneyHolds.Add(h);
            await db.SaveChangesAsync(ct);
            return WalletResult.Success(h.Id);
        }, ct);

    /// <summary>Máy xác nhận đã chạy → trừ tiền chính thức. Quá hạn giữ thì KHÔNG trừ.</summary>
    public Task<WalletResult> CommitAsync(long holdId, CancellationToken ct = default) =>
        InTransactionAsync(async db =>
        {
            var h = await db.MoneyHolds.FirstOrDefaultAsync(x => x.Id == holdId, ct);
            if (h == null) return WalletResult.Fail("Không tìm thấy khoản tạm giữ.");
            if (h.TrangThai == HoldStatus.DaChot)
                return WalletResult.Success((await FindAsync(db, h.TenantId, h.ReferenceId, MoneyEntryType.ThanhToan, ct))!.Id, duplicate: true);
            var now = Now;
            if (h.TrangThai != HoldStatus.DangGiu || h.HetHanLuc <= now)
                return WalletResult.Fail("Quá thời gian chờ máy, tiền đã được trả lại ví của khách.");
            var e = Add(db, h.TenantId, h.CustomerId, MoneyEntryType.ThanhToan, -h.SoTien, h.ReferenceId, now, null, null, null, h.GhiChu);
            h.TrangThai = HoldStatus.DaChot;
            h.XuLyLuc = now;
            await db.SaveChangesAsync(ct);
            return WalletResult.Success(e.Id);
        }, ct);

    /// <summary>
    /// Lượt không chạy trọn (máy không bật, lỗi, bị dừng): thả khoản đang giữ, hoặc trả lại ví nếu đã trừ. Gọi lặp không trả hai lần.
    /// </summary>
    public Task<WalletResult> GiveBackAsync(long holdId, string lyDo, CancellationToken ct = default) =>
        InTransactionAsync(async db =>
        {
            var h = await db.MoneyHolds.FirstOrDefaultAsync(x => x.Id == holdId, ct);
            if (h == null) return WalletResult.Fail("Không tìm thấy khoản tạm giữ.");
            if (h.TrangThai == HoldStatus.DaChot)
            {
                if (await FindAsync(db, h.TenantId, h.ReferenceId, MoneyEntryType.HoanLuot, ct) is { } da) return WalletResult.Success(da.Id, duplicate: true);
                var e = Add(db, h.TenantId, h.CustomerId, MoneyEntryType.HoanLuot, h.SoTien, h.ReferenceId, Now, null, null, "Hệ thống", lyDo);
                await db.SaveChangesAsync(ct);
                return WalletResult.Success(e.Id);
            }
            if (h.TrangThai == HoldStatus.DangGiu)
            {
                h.TrangThai = HoldStatus.DaTra;
                h.XuLyLuc = Now;
                await db.SaveChangesAsync(ct);
            }
            return WalletResult.Success(h.Id);
        }, ct);

    // ------------------------------------------------------------------ tiện ích

    private static MoneyLedger Add(AppDbContext db, int tenantId, int customerId, MoneyEntryType loai, decimal soTien, string referenceId, DateTime now,
        MoneyMethod? hinhThuc = null, string? nguoiThuId = null, string? nguoi = null, string? ghiChu = null)
    {
        var e = new MoneyLedger
        {
            TenantId = tenantId, CustomerId = customerId, Loai = loai, SoTien = soTien, ReferenceId = referenceId, ThoiGian = now,
            HinhThuc = hinhThuc, NguoiThuId = nguoiThuId, NguoiThucHien = Cut(nguoi, 150), GhiChu = Cut(ghiChu, 300),
        };
        db.MoneyLedgers.Add(e);
        return e;
    }

    private static Task<MoneyLedger?> FindAsync(AppDbContext db, int tenantId, string referenceId, MoneyEntryType loai, CancellationToken ct) =>
        db.MoneyLedgers.FirstOrDefaultAsync(l => l.TenantId == tenantId && l.ReferenceId == referenceId && l.Loai == loai, ct);

    private static async Task<WalletResult?> LockedAsync(AppDbContext db, int customerId, CancellationToken ct) =>
        await db.Customers.Where(c => c.Id == customerId).Select(c => (bool?)c.DangHoatDong).FirstOrDefaultAsync(ct) switch
        {
            null => WalletResult.Fail("Không tìm thấy khách hàng."),
            false => WalletResult.Fail("Tài khoản khách đang bị khóa."),
            _ => null,
        };

    private async Task<WalletResult?> NotEnoughAsync(AppDbContext db, int customerId, int tenantId, decimal soTien, CancellationToken ct)
    {
        var co = await AvailableAsync(db, customerId, tenantId, Now, ct);
        return co < soTien ? WalletResult.Fail($"Ví chỉ còn {MoneyWalletRules.Money(co)}, cần {MoneyWalletRules.Money(soTien)}.") : null;
    }

    /// <summary>Hai yêu cầu đụng nhau thì tự thử lại: lũy đẳng nên lần sau trả đúng kết quả cũ, người bấm không thấy báo lỗi rồi nạp thêm lần nữa.</summary>
    private async Task<WalletResult> InTransactionAsync(Func<AppDbContext, Task<WalletResult>> work, CancellationToken ct)
    {
        for (var lan = 1; ; lan++)
        try
        {
            await using var db = _dbf.Create();
            await using var tx = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct)
                : null;
            // Xếp hàng các giao dịch ví (mỗi cái vài mili giây): không khóa chéo nhau, khách bấm nhiều lần không phải chờ SQL Server gỡ khóa.
            if (db.Database.IsSqlServer())
                await db.Database.ExecuteSqlRawAsync("EXEC sp_getapplock @Resource = N'ViTien', @LockMode = N'Exclusive', @LockTimeout = 5000", ct);
            var r = await work(db);
            if (tx != null && r.Ok) await tx.CommitAsync(ct);
            return r;
        }
        catch (Exception ex) when (DbConflicts.IsConflict(ex))
        {
            if (lan < 4)
            {
                await Task.Delay(Random.Shared.Next(20, 120) * lan, ct);
                continue;
            }
            return WalletResult.Fail("Hệ thống đang xử lý một yêu cầu khác. Vui lòng thử lại sau vài giây.");
        }
    }

    private static string? Cut(string? s, int n) => string.IsNullOrWhiteSpace(s) ? null : s.Trim() is var t && t.Length > n ? t[..n] : s.Trim();
}
