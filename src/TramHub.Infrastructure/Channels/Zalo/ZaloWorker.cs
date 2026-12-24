using TramHub.Core.Shared.Billing;
using TramHub.Core.Shared;
using TramHub.Core.Loyalty;
using TramHub.Core.Channels.Zalo;
using TramHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TramHub.Infrastructure.Shared.Wallet;

namespace TramHub.Infrastructure.Channels.Zalo;

/// <summary>
/// Gửi thông báo đang xếp hàng: gom mọi thông báo chờ của cùng một người thành MỘT tin,
/// chỉ gửi trong hạn tin tư vấn miễn phí (7 ngày từ lần người dùng tương tác gần nhất).
/// </summary>
public sealed class ZaloOutboxProcessor
{
    /// <summary>Chờ một lúc để gom các thông báo phát sinh liền nhau (VD nhập Excel cộng điểm nhiều phiếu).</summary>
    public static readonly TimeSpan BatchDelay = TimeSpan.FromSeconds(60);
    public const int MaxAttempts = 3;

    private readonly ZaloSender _sender;
    private readonly ZaloOptions _options;

    public ZaloOutboxProcessor(ZaloSender sender, ZaloOptions options)
    {
        _sender = sender;
        _options = options;
    }

    public async Task<int> RunAsync(AppDbContext db, DateTime now, CancellationToken ct = default)
    {
        var cutoff = now - BatchDelay;
        var quiet = _options.GioYenLang && ZaloQuietHours.IsQuiet(now);
        var loaiCho = ZaloQuietHours.LoaiCho;
        var rows = await db.ZaloOutbounds.Where(o => o.TrangThai == ZaloOutboundStatus.ChoGui && o.TaoLuc <= cutoff
                && !(quiet && o.DoiTuong == ZaloRecipientKind.Khach && loaiCho.Contains(o.Loai)))
            .OrderBy(o => o.Id).Take(500).ToListAsync(ct);
        if (rows.Count == 0) return 0;

        var oaByTenant = new Dictionary<int, ZaloOa?>();
        var ownersByTenant = new Dictionary<int, List<string>>();
        // follower → các dòng gửi cho người đó
        var groups = new Dictionary<long, (ZaloOa Oa, ZaloFollower F, List<ZaloOutbound> Rows)>();
        var rowRecipients = new Dictionary<long, int>();

        foreach (var row in rows)
        {
            if (row.TenantId is not int tid)
            {
                Skip(row, "Thiếu chủ đầu tư.");
                continue;
            }
            if (!oaByTenant.TryGetValue(tid, out var oa))
                oaByTenant[tid] = oa = await ZaloOaResolver.ForTenantAsync(db, tid, ct);
            if (oa == null)
            {
                Skip(row, "Chủ đầu tư chưa kết nối Zalo OA.");
                continue;
            }

            List<ZaloFollower> targets;
            if (row.DoiTuong == ZaloRecipientKind.Khach && row.CustomerId is int cid)
            {
                targets = await db.ZaloFollowers.Where(f => f.ZaloOaId == oa.Id && f.CustomerId == cid && f.DangQuanTam)
                    .OrderByDescending(f => f.TuongTacCuoi).Take(1).ToListAsync(ct);
            }
            else if (row.DoiTuong == ZaloRecipientKind.ChuDauTu)
            {
                if (!ownersByTenant.TryGetValue(tid, out var owners))
                    ownersByTenant[tid] = owners = await ZaloReports.OwnerUserIdsAsync(db, tid, ct);
                targets = owners.Count == 0
                    ? new()
                    : await db.ZaloFollowers.Where(f => f.ZaloOaId == oa.Id && f.UserId != null && owners.Contains(f.UserId) && f.DangQuanTam).ToListAsync(ct);
            }
            else
            {
                Skip(row, "Không xác định người nhận.");
                continue;
            }

            if (targets.Count == 0)
            {
                Skip(row, row.DoiTuong == ZaloRecipientKind.Khach ? "Khách chưa liên kết Zalo." : "Chủ đầu tư chưa liên kết Zalo.");
                continue;
            }
            var inWindow = targets.Where(f => ZaloWindow.CanSendFree(f.TuongTacCuoi, now)).ToList();
            if (inWindow.Count == 0)
            {
                Skip(row, "Quá 7 ngày người nhận chưa nhắn OA (Zalo không cho gửi tin tư vấn).");
                continue;
            }
            row.ZaloOaId = oa.Id;
            rowRecipients[row.Id] = inWindow.Count;
            foreach (var f in inWindow)
            {
                if (!groups.TryGetValue(f.Id, out var g)) groups[f.Id] = g = (oa, f, new List<ZaloOutbound>());
                g.Rows.Add(row);
            }
        }

        var delivered = new Dictionary<long, int>();
        var failures = new Dictionary<long, string>();
        var sent = 0;
        foreach (var (oa, f, list) in groups.Values)
        {
            var text = await ComposeAsync(db, f, list, ct);
            var r = await _sender.DeliverAsync(db, oa, t => _sender.Api.SendTextAsync(t, f.ZaloUserId, text, ct), ct);
            foreach (var row in list)
            {
                if (r.Ok) delivered[row.Id] = delivered.GetValueOrDefault(row.Id) + 1;
                else failures[row.Id] = $"{r.Message} (mã {r.Error})";
            }
            if (r.Ok)
            {
                sent++;
                if (list.Count == 1) list[0].ZaloUserId = f.ZaloUserId;
            }
        }

        foreach (var row in rows.Where(r => rowRecipients.ContainsKey(r.Id)))
        {
            row.SoLanThu++;
            if (delivered.ContainsKey(row.Id))
            {
                row.TrangThai = ZaloOutboundStatus.DaGui;
                row.GuiLuc = now;
                row.Loi = null;
            }
            else
            {
                row.Loi = Cut(failures.GetValueOrDefault(row.Id, "Gửi lỗi."));
                if (row.SoLanThu >= MaxAttempts) row.TrangThai = ZaloOutboundStatus.Loi;
            }
        }
        await db.SaveChangesAsync(ct);
        return sent;
    }

    private async Task<string> ComposeAsync(AppDbContext db, ZaloFollower f, List<ZaloOutbound> rows, CancellationToken ct)
    {
        var text = ZaloText.Digest(rows.Select(r => r.NoiDung).ToList());
        var extra = new List<string>();
        if (f.CustomerId is int cid)
        {
            foreach (var tid in rows.Where(r => ZaloKinds.ShowsBalance(r.Loai)).Select(r => r.TenantId!.Value).Distinct())
            {
                var name = await db.Tenants.Where(t => t.Id == tid).Select(t => t.Ten).FirstOrDefaultAsync(ct) ?? "";
                extra.Add(ZaloText.Balance(name, await WalletLedger.AvailableAsync(db, cid, tid, ct)));
            }
        }
        if (rows.Any(r => r.Loai == ZaloKinds.PhieuXemLai))
            extra.Add("Xem phiếu: " + _options.Url("/Manage/PhieuTichDiem?TrangThai=2"));
        return extra.Count == 0 ? text : ZaloText.Truncate(text + "\n\n" + string.Join('\n', extra));
    }

    private static void Skip(ZaloOutbound row, string reason)
    {
        row.TrangThai = ZaloOutboundStatus.BoQua;
        row.Loi = reason;
    }

    private static string Cut(string s) => s.Length > 500 ? s[..500] : s;
}

/// <summary>Việc định kỳ hằng ngày (mỗi việc tối đa 1 lần / ngày, ghi ScheduledJobRuns).</summary>
public sealed class ZaloDailyJobs
{
    private readonly ZaloOptions _options;

    public ZaloDailyJobs(ZaloOptions options) => _options = options;

    public async Task RunDueAsync(AppDbContext db, DateTime now, CancellationToken ct = default)
    {
        if (now.Hour is >= 8 and < 12) await OnceAsync(db, "zalo-nhac-excel", now, () => ImportRemindersAsync(db, now, ct), ct);
        if (now.Hour is >= 9 and < 21) await OnceAsync(db, "zalo-nhac-ma", now, () => ExpiringCodesAsync(db, now, ct), ct);
        if (now.Hour is >= 9 and < 21) await OnceAsync(db, "zalo-nhac-gia-han", now, () => RenewalRemindersAsync(db, now, ct), ct);
        if (now.Hour is >= 21 and < 24) await OnceAsync(db, "zalo-bao-cao", now, () => ReportsAsync(db, now, ct), ct);
        if (now.Hour is >= 9 and < 21) await OnceAsync(db, "zalo-thuong-lien-ket", now, () => LinkBonusesAsync(db, now, ct), ct);
    }

    /// <summary>
    /// Thưởng liên kết Zalo cho khách mới đã liên kết nhưng lúc đó chưa có điểm thật (phiếu chờ Excel…). Báo khách qua Zalo.
    /// </summary>
    public static async Task<string> LinkBonusesAsync(AppDbContext db, DateTime now, CancellationToken ct)
    {
        var from = now.AddDays(-WelcomeBonusRules.XetTrongNgay);
        var ids = await db.ZaloFollowers.AsNoTracking()
            .Where(f => f.CustomerId != null)
            .Join(db.Customers.Where(c => c.DangHoatDong && c.NgayTao >= from), f => f.CustomerId, c => c.Id, (f, c) => c.Id)
            .Distinct().ToListAsync(ct);
        var count = 0;
        foreach (var id in ids)
        {
            var g = await WelcomeBonus.GrantAsync(db, id, WelcomeBonusKind.LienKetZalo, now, ct);
            if (g == null) continue;
            ZaloNotify.Customer(db, g.TenantId, id, ZaloKinds.CongDiem, $"🎁 Tặng bạn {g.SoDiem} điểm vì đã liên kết Zalo với ví {g.TenChuDauTu}. Nhắn 1 để xem điểm.");
            count++;
        }
        return $"Thưởng liên kết Zalo {count} khách";
    }

    private static async Task OnceAsync(AppDbContext db, string key, DateTime now, Func<Task<string>> job, CancellationToken ct)
    {
        var day = now.Date;
        if (await db.ScheduledJobRuns.AnyAsync(j => j.Khoa == key && j.Ngay == day, ct)) return;
        var run = new ScheduledJobRun { Khoa = key, Ngay = day, ChayLuc = now };
        db.ScheduledJobRuns.Add(run);
        try
        {
            await db.SaveChangesAsync(ct); // chỉ mục duy nhất chặn chạy trùng
        }
        catch (DbUpdateException)
        {
            db.Entry(run).State = EntityState.Detached;
            return;
        }
        run.KetQua = await job();
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Chủ đầu tư có OA (bật nhắc) mà chưa có phiên sạc nào của ngày hôm qua.</summary>
    public async Task<string> ImportRemindersAsync(AppDbContext db, DateTime now, CancellationToken ct)
    {
        var yesterday = now.Date.AddDays(-1);
        var count = 0;
        foreach (var tid in await ActiveTenantIdsAsync(db, ct))
        {
            var oa = await ZaloOaResolver.ForTenantAsync(db, tid, ct);
            if (oa is not { NhacNhapExcel: true }) continue;
            if (!await db.Stations.AnyAsync(s => s.TenantId == tid && s.DangHoatDong, ct)) continue;
            var has = await db.ChargingSessions.AnyAsync(s => s.TenantId == tid && s.BatDau >= yesterday && s.BatDau < now.Date, ct);
            if (has) continue;
            var name = await db.Tenants.Where(t => t.Id == tid).Select(t => t.Ten).FirstAsync(ct);
            ZaloNotify.Owners(db, tid, ZaloKinds.NhacExcel, ZaloText.ImportReminder(name, yesterday, _options.Url("/Manage/NhapExcel")));
            count++;
        }
        return $"Nhắc {count} chủ đầu tư";
    }

    /// <summary>Mã còn ≤ 2 ngày hết hạn, chưa dùng, chưa nhắc.</summary>
    public static async Task<string> ExpiringCodesAsync(AppDbContext db, DateTime now, CancellationToken ct)
    {
        var limit = now.AddDays(2);
        var codes = await db.Redemptions
            .Where(r => r.TrangThai == RedemptionStatus.ChuaDung && !r.DaNhacHetHan && r.HetHan > now && r.HetHan <= limit)
            .Take(1000).ToListAsync(ct);
        foreach (var r in codes)
        {
            r.DaNhacHetHan = true;
            ZaloNotify.Customer(db, r.TenantId, r.CustomerId, ZaloKinds.MaHetHan, ZaloText.ExpiringCode(r.MaKhuyenMai, r.TenQua, r.HetHan));
        }
        return $"Nhắc {codes.Count} mã";
    }

    /// <summary>Nhắc gia hạn gói theo lịch <see cref="SubscriptionRules.NenNhac"/> (trước hạn 15/7/3/1/0 ngày, mỗi ngày ân hạn…).</summary>
    public async Task<string> RenewalRemindersAsync(AppDbContext db, DateTime now, CancellationToken ct)
    {
        var tenants = await db.Tenants.AsNoTracking().Where(t => t.DangHoatDong && t.HetHan != null)
            .Select(t => new { t.Id, t.Ten, t.HetHan, t.LaDungThu, t.TamKichHoatDen }).ToListAsync(ct);
        var count = 0;
        foreach (var t in tenants)
        {
            var a = SubscriptionRules.Evaluate(t.HetHan, t.LaDungThu, now, t.TamKichHoatDen);
            if (!SubscriptionRules.NenNhac(a)) continue;
            ZaloNotify.Owners(db, t.Id, ZaloKinds.GiaHan, ZaloText.RenewalReminder(t.Ten, a, _options.Url("/Manage/GoiDichVu")));
            count++;
        }
        return $"Nhắc gia hạn {count} chủ đầu tư";
    }

    public static async Task<string> ReportsAsync(AppDbContext db, DateTime now, CancellationToken ct)
    {
        var count = 0;
        foreach (var tid in await ActiveTenantIdsAsync(db, ct))
        {
            var oa = await ZaloOaResolver.ForTenantAsync(db, tid, ct);
            if (oa is not { BaoCaoCuoiNgay: true }) continue;
            var report = await ZaloReports.BuildAsync(db, tid, now.Date, ct);
            ZaloNotify.Owners(db, tid, ZaloKinds.BaoCao, ZaloText.Report(report));
            count++;
        }
        return $"Báo cáo {count} chủ đầu tư";
    }

    private static Task<List<int>> ActiveTenantIdsAsync(AppDbContext db, CancellationToken ct) =>
        db.Tenants.Where(t => t.DangHoatDong).Select(t => t.Id).ToListAsync(ct);
}

/// <summary>Xử lý sự kiện webhook theo hàng đợi, gửi thông báo đã gom, chạy việc định kỳ.</summary>
public sealed class ZaloWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ZaloSignal _signal;
    private readonly ZaloOptions _options;
    private readonly ILogger<ZaloWorker> _log;
    private DateTime _lastOutbox = DateTime.MinValue;
    private DateTime _lastDaily = DateTime.MinValue;

    public ZaloWorker(IServiceScopeFactory scopes, ZaloSignal signal, ZaloOptions options, ILogger<ZaloWorker> log)
    {
        _scopes = scopes;
        _signal = signal;
        _options = options;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.WorkerEnabled) return;
        await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await TickAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _log.LogError(ex, "Tác vụ nền Zalo lỗi");
            }
            try { await _signal.WaitAsync(TimeSpan.FromSeconds(5), stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task TickAsync(CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var sp = scope.ServiceProvider;
        var dbf = sp.GetRequiredService<SystemDbFactory>();

        // 1. Sự kiện đến (cũ trước); lỗi thì thử lại tối đa 3 lần.
        await using (var db = dbf.Create())
        {
            var pending = await db.ZaloInbounds.Where(x => x.XuLyLuc == null).OrderBy(x => x.Id).Select(x => x.Id).Take(20).ToListAsync(ct);
            foreach (var id in pending) await ProcessInboundAsync(sp, dbf, id, ct);
        }

        var now = DateTime.Now;
        if (now - _lastOutbox >= TimeSpan.FromSeconds(30))
        {
            _lastOutbox = now;
            await using var db = dbf.Create();
            await sp.GetRequiredService<ZaloOutboxProcessor>().RunAsync(db, now, ct);
        }
        if (now - _lastDaily >= TimeSpan.FromMinutes(1))
        {
            _lastDaily = now;
            await using var db = dbf.Create();
            await sp.GetRequiredService<ZaloDailyJobs>().RunDueAsync(db, now, ct);
        }
    }

    private async Task ProcessInboundAsync(IServiceProvider sp, SystemDbFactory dbf, long id, CancellationToken ct)
    {
        await using var db = dbf.Create();
        var ev = await db.ZaloInbounds.FirstOrDefaultAsync(x => x.Id == id && x.XuLyLuc == null, ct);
        if (ev == null) return;
        ev.SoLanThu++;
        await db.SaveChangesAsync(ct);
        try
        {
            await sp.GetRequiredService<ZaloConversationService>().ProcessAsync(db, ev, ct);
            ev.XuLyLuc = DateTime.Now;
            ev.Loi = null;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _log.LogError(ex, "Xử lý sự kiện Zalo #{Id} lỗi", id);
            ev.Loi = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
            if (ev.SoLanThu >= 3) ev.XuLyLuc = DateTime.Now;
            db.ChangeTracker.Entries().Where(e => e.Entity != ev && e.State != EntityState.Unchanged).ToList()
                .ForEach(e => e.State = EntityState.Detached);
        }
        await db.SaveChangesAsync(CancellationToken.None);
    }
}
