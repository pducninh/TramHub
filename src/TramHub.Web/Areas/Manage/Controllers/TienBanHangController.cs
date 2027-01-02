using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Pos;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Pos;
using TramHub.Web.Controllers;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Manage.Controllers;

public sealed class TienBanHangViewModel
{
    public List<PosPlace> Places { get; init; } = [];
    public PosPlace Place { get; init; } = null!;
    /// <summary>Tài khoản khai ngay ở người bán này; null = chưa có.</summary>
    public PosBankAccount? Bank { get; init; }
    public IPosCheckoutConfig? Config { get; init; }
    /// <summary>Quán của chủ trạm chưa có tài khoản riêng → tiền vào tài khoản quầy, kết nối ở quầy.</summary>
    public bool DungChungQuay { get; init; }
    public string WebhookUrl { get; init; } = "";
    /// <summary>Khóa vừa tạo — chỉ hiện một lần.</summary>
    public string? KhoaMoi { get; init; }
    public bool TatCa { get; init; }
    public List<PosBankPayment> Items { get; init; } = [];
    public Dictionary<long, PosOrder> Orders { get; init; } = [];
    public Dictionary<long, decimal> DaNhan { get; init; } = [];
    public List<PosMissingTransfer> ThieuTien { get; init; } = [];
    /// <summary>Trạm để mở trang Thu tiền &amp; in.</summary>
    public int? TramId { get; init; }
    public DateTime Now { get; init; }

    public bool CanXuLy(PosBankPayment p) => PosBankRules.CanXuLy(p, p.OrderId is long i ? Orders.GetValueOrDefault(i) : null, p.OrderId is long j ? DaNhan.GetValueOrDefault(j) : 0, Now);
}

/// <summary>Tự nhận tiền chuyển khoản bán hàng qua SePay: kết nối từng người bán, tiền về, hóa đơn ghi chuyển khoản mà chưa thấy tiền.</summary>
[Area("Manage"), Authorize(Policy = Policies.BanHang), RequireModule(SourceModule.Pos)]
public class TienBanHangController : Controller
{
    private readonly AppDbContext _db;
    private readonly PosAccess _access;
    private readonly AuditWriter _audit;
    private readonly SiteOptions _site;

    public TienBanHangController(AppDbContext db, PosAccess access, AuditWriter audit, SiteOptions site)
    {
        _db = db;
        _access = access;
        _audit = audit;
        _site = site;
    }

    private int Tid => _db.CurrentTenantId ?? 0;

    public async Task<IActionResult> Index(int? quan, bool tatCa = false, CancellationToken ct = default)
    {
        var places = await _access.PlacesAsync(ct);
        var place = places.FirstOrDefault(p => p.Quan == quan) ?? places.FirstOrDefault();
        if (place == null) return Forbid();
        var now = DateTime.Now;
        var shop = place.Quan is int q ? await _db.PosShops.AsNoTracking().FirstAsync(s => s.Id == q, ct) : null;
        IPosCheckoutConfig cfg = shop != null ? shop : await PosService.SettingAsync(_db, Tid, ct);
        var query = _db.PosBankPayments.AsNoTracking().Where(p => p.ShopId == place.Quan);
        if (!tatCa) query = query.Where(p => p.KetQua != PosBankResult.KhongCoMa && p.KetQua != PosBankResult.KhacTaiKhoan);
        var items = await query.OrderByDescending(p => p.Id).Take(100).ToListAsync(ct);
        var ids = items.Where(p => p.OrderId != null).Select(p => p.OrderId!.Value).Distinct().ToList();
        // Đơn đã gộp sau khi tiền về: xem theo hóa đơn gộp.
        var orders = await _db.PosOrders.AsNoTracking().Where(o => ids.Contains(o.Id)).ToDictionaryAsync(o => o.Id, ct);
        var dich = orders.Values.Where(o => o.GopVaoId != null).Select(o => o.GopVaoId!.Value).Distinct().ToList();
        var gop = await _db.PosOrders.AsNoTracking().Where(o => dich.Contains(o.Id)).ToDictionaryAsync(o => o.Id, ct);
        foreach (var o in orders.Values.Where(o => o.GopVaoId != null).ToList())
            if (gop.TryGetValue(o.GopVaoId!.Value, out var d)) orders[o.Id] = d;
        var nhan = await PosBankService.ReceivedAsync(_db, orders.Values.Select(o => o.Id).Distinct().ToList(), 0, ct);
        var bank = PosShopRules.BankOf(cfg);
        var tu = cfg.SePayKhoaLuc > now.AddDays(-7) ? cfg.SePayKhoaLuc.Value : now.AddDays(-7);
        return View(new TienBanHangViewModel
        {
            Places = places, Place = place, Bank = bank, Config = cfg, TatCa = tatCa, Items = items, Orders = orders, Now = now,
            DaNhan = orders.ToDictionary(o => o.Key, o => nhan.GetValueOrDefault(o.Value.Id)),
            DungChungQuay = bank == null && shop is { LaCuaChuTram: true },
            WebhookUrl = _site.Url(TienBanHangWebhookController.Path(Tid, place.Quan)),
            KhoaMoi = TempData["SePayKhoaBan"] as string,
            ThieuTien = PosBankRules.DangChay(cfg) ? await PosBankService.MissingAsync(_db, place.Quan, tu, now, ct) : [],
            TramId = shop?.StationId ?? await _db.Stations.Where(s => s.DangHoatDong).OrderBy(s => s.Id).Select(s => (int?)s.Id).FirstOrDefaultAsync(ct),
        });
    }

    private async Task<IPosCheckoutConfig?> ConfigAsync(int? quan, CancellationToken ct) => quan is int q
        ? await _db.PosShops.FirstOrDefaultAsync(s => s.Id == q, ct) : await _db.PosSettings.FirstOrDefaultAsync(ct);

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TaoKhoa(int? quan, CancellationToken ct)
    {
        if (!await _access.CanConfigureAsync(quan, ct)) return Forbid();
        var c = await ConfigAsync(quan, ct);
        if (PosShopRules.BankOf(c) is not { } bank)
        {
            TempData["Error"] = "Hãy lưu tài khoản nhận tiền trước khi kết nối SePay.";
            return RedirectToAction(nameof(Index), new { quan });
        }
        var key = PosBankRules.NewKey();
        (c!.SePayKhoaHash, c.SePayKhoaLuc, c.SePayTinCuoiLuc) = (PosBankRules.HashKey(key), DateTime.Now, null);
        _audit.Add("Tạo khóa SePay bán hàng", $"{Ten(c)} – {bank.Bin} {bank.AccountNo}");
        await _db.SaveChangesAsync(ct);
        TempData["SePayKhoaBan"] = key;
        return RedirectToAction(nameof(Index), new { quan });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> NgatKetNoi(int? quan, CancellationToken ct)
    {
        if (!await _access.CanConfigureAsync(quan, ct)) return Forbid();
        if (await ConfigAsync(quan, ct) is { } c)
        {
            (c.SePayKhoaHash, c.SePayKhoaLuc, c.SePayTinCuoiLuc) = (null, null, null);
            _audit.Add("Ngắt SePay bán hàng", Ten(c));
            await _db.SaveChangesAsync(ct);
        }
        TempData["Success"] = "Đã ngắt SePay. Nhân viên cần tự kiểm tra tiền về như trước.";
        return RedirectToAction(nameof(Index), new { quan });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DaXuLy(long id, CancellationToken ct)
    {
        var p = await _db.PosBankPayments.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p == null) return NotFound();
        if (!await _access.CanConfigureAsync(p.ShopId, ct)) return Forbid();
        var ten = User.FindFirst(AppClaims.HoTen)?.Value ?? User.Identity?.Name ?? "Chủ quán";
        p.XuLyLuc ??= DateTime.Now;
        p.NguoiXuLy ??= ten.Length > 150 ? ten[..150] : ten;
        _audit.Add("Đã xử lý tiền bán hàng", $"{p.MaGiaoDich} · {PosRules.Money(p.SoTien)}");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = "Đã đánh dấu xử lý xong.";
        return RedirectToAction(nameof(Index), new { quan = p.ShopId });
    }

    private static string Ten(IPosCheckoutConfig c) => c is PosShop s ? s.Ten : PosSellers.TenQuayChuTram;
}
