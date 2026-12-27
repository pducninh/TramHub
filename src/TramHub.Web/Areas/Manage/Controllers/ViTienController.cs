using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Channels.Zalo;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Text;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared;
using TramHub.Infrastructure.Shared.Wallet;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Manage.Controllers;

public sealed class ViTienViewModel
{
    public bool LaChuTram { get; set; }
    public bool DangBat { get; set; }

    /// <summary>Tổng tiền khách đang gửi: trạm còn nợ khách, chưa phải doanh thu.</summary>
    public decimal TongSoDu { get; set; }
    public int SoKhach { get; set; }
    public decimal NapThang { get; set; }
    public decimal DungThang { get; set; }
    public List<MoneyTopUp> ChoXacNhan { get; set; } = [];
    public List<MoneyLedger> GanDay { get; set; } = [];
}

public sealed class ViTienKhachViewModel
{
    public bool LaChuTram { get; set; }
    public bool ChoNap { get; set; }
    public string SoDienThoai { get; set; } = "";

    /// <summary>null = số chưa có tài khoản, sẽ mở khi nạp.</summary>
    public int? CustomerId { get; set; }
    public decimal SoDu { get; set; }

    /// <summary>Tên Zalo đang liên kết với số này — hỏi khách có đúng không trước khi nhận tiền.</summary>
    public List<string> Zalo { get; set; } = [];
    public string Ma { get; set; } = "";
    public List<MoneyLedger> LichSu { get; set; } = [];
    public HashSet<string> DaHuy { get; set; } = [];
}

/// <summary>Ví tiền khách nạp trước để rửa xe. Tiền nạp là tiền giữ hộ khách; doanh thu và hóa đơn tính khi khách dùng.</summary>
[Area("Manage"), Authorize(Policy = Policies.NhanVienTram), RequireModule(SourceModule.CarWash)]
public class ViTienController : Controller
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly MoneyWallet _wallet;
    private readonly AuditWriter _audit;

    public ViTienController(AppDbContext db, ITenantContext tenant, MoneyWallet wallet, AuditWriter audit)
    {
        _db = db;
        _tenant = tenant;
        _wallet = wallet;
        _audit = audit;
    }

    private int Tid => _tenant.TenantId!.Value;
    private bool LaChuTram => User.IsInRole(Roles.ChuDauTu);
    private string TenToi => User.FindFirst(AppClaims.HoTen)?.Value ?? User.Identity?.Name ?? "Nhân viên";

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var now = DateTime.Now;
        var tenant = await _db.Tenants.AsNoTracking().FirstAsync(t => t.Id == Tid, ct);
        var vm = new ViTienViewModel { LaChuTram = LaChuTram, DangBat = tenant.ChoNapTien };
        var so = _db.MoneyLedgers.AsNoTracking();
        if (LaChuTram)
        {
            var thang = new DateTime(now.Year, now.Month, 1);
            vm.TongSoDu = await so.SumAsync(l => (decimal?)l.SoTien, ct) ?? 0;
            vm.SoKhach = await so.GroupBy(l => l.CustomerId).CountAsync(g => g.Sum(l => l.SoTien) > 0, ct);
            vm.NapThang = await so.Where(l => l.ThoiGian >= thang && (l.Loai == MoneyEntryType.Nap || l.Loai == MoneyEntryType.HuyNap)).SumAsync(l => (decimal?)l.SoTien, ct) ?? 0;
            vm.DungThang = -(await so.Where(l => l.ThoiGian >= thang && (l.Loai == MoneyEntryType.ThanhToan || l.Loai == MoneyEntryType.HoanLuot)).SumAsync(l => (decimal?)l.SoTien, ct) ?? 0);
            vm.ChoXacNhan = await _db.MoneyTopUps.AsNoTracking().Include(t => t.Customer)
                .Where(t => t.TrangThai == MoneyTopUpStatus.ChoTien && t.TaoLuc >= now.AddDays(-7)).OrderByDescending(t => t.Id).Take(50).ToListAsync(ct);
        }
        else
        {
            so = so.Where(l => l.NguoiThuId == _tenant.UserId);
        }
        vm.GanDay = await so.Include(l => l.Customer).OrderByDescending(l => l.Id).Take(30).ToListAsync(ct);
        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Khach(string? sdt, CancellationToken ct)
    {
        if (TextNormalizer.Phone(sdt) is not { } phone) return Loi("Số điện thoại chưa đúng (10 chữ số).");
        var tenant = await _db.Tenants.AsNoTracking().FirstAsync(t => t.Id == Tid, ct);
        var c = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.SoDienThoai == phone, ct);
        var vm = new ViTienKhachViewModel
        {
            LaChuTram = LaChuTram, SoDienThoai = phone, CustomerId = c?.Id, Ma = MoneyWalletRules.NewCode(),
            ChoNap = MoneyWalletRules.ChoNap(tenant, DateTime.Now),
        };
        if (c != null)
        {
            vm.SoDu = await MoneyWallet.BalanceAsync(_db, c.Id, Tid, ct);
            vm.LichSu = await _db.MoneyLedgers.AsNoTracking().Where(l => l.CustomerId == c.Id).OrderByDescending(l => l.Id).Take(30).ToListAsync(ct);
            vm.DaHuy = vm.LichSu.Where(l => l.Loai == MoneyEntryType.HuyNap).Select(l => l.ReferenceId).ToHashSet();
            // Chỉ hiện tên Zalo của khách đã dùng trạm này (hoặc quan tâm OA của trạm), không để dò tên theo số bất kỳ.
            var khachCuaTram = c.TaoTaiTenantId == Tid || vm.LichSu.Count > 0 || await _db.PointLedgers.AnyAsync(l => l.CustomerId == c.Id, ct);
            vm.Zalo = await _db.ZaloFollowers.AsNoTracking().Where(f => f.CustomerId == c.Id && (khachCuaTram || f.ZaloOa!.TenantId == Tid)).Select(f => f.TenHienThi ?? "(không rõ tên)").Take(3).ToListAsync(ct);
        }
        return View(vm);
    }

    /// <summary>Nhận tiền mặt của khách. Chuyển khoản vào tài khoản trạm thì chỉ chủ trạm được ghi (nhân viên không thấy tiền về).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Nap(string? sdt, string? soTien, bool laChuyenKhoan, string? ma, CancellationToken ct)
    {
        if (TextNormalizer.Phone(sdt) is not { } phone) return Loi("Số điện thoại chưa đúng (10 chữ số).");
        if (PosRules.ParseVnd(soTien) is not { } tien) return Loi("Số tiền nạp chưa đúng.", phone);
        if (laChuyenKhoan && !LaChuTram) return Loi("Khách chuyển khoản thì để khách tự nạp trên trang Ví, hoặc nhờ chủ trạm ghi.", phone);
        var tenant = await _db.Tenants.AsNoTracking().FirstAsync(t => t.Id == Tid, ct);
        if (!MoneyWalletRules.ChoNap(tenant, DateTime.Now)) return Loi("Trạm chưa nhận nạp tiền vào ví.", phone);
        if (MoneyWalletRules.KiemTraNap(tien, 0) is { } loi) return Loi(loi, phone);

        var c = (await CustomerSignup.CreateAsync(_db, phone, null, Tid, ct)).Customer!;
        var r = await _wallet.TopUpAsync(c.Id, Tid, tien, laChuyenKhoan ? MoneyMethod.ChuyenKhoan : MoneyMethod.TienMat, ma ?? "", _tenant.UserId, TenToi, ct);
        if (!r.Ok) return Loi(r.Error, phone);
        var soDu = await MoneyWallet.BalanceAsync(_db, c.Id, Tid, ct);
        if (!r.Duplicate)
        {
            ZaloNotify.Customer(_db, Tid, c.Id, ZaloKinds.ViTien, ZaloText.MoneyToppedUp(tien, soDu));
            _audit.Add("Nạp tiền ví khách", $"{phone}: {MoneyWalletRules.Money(tien)} ({(laChuyenKhoan ? "chuyển khoản" : "tiền mặt")})");
            await _db.SaveChangesAsync(ct);
        }
        TempData["Success"] = $"Đã nạp {MoneyWalletRules.Money(tien)} cho {phone}. Số dư: {MoneyWalletRules.Money(soDu)}.";
        return RedirectToAction(nameof(Khach), new { sdt = phone });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> BatTat(bool bat, CancellationToken ct)
    {
        var tenant = await _db.Tenants.FirstAsync(t => t.Id == Tid, ct);
        tenant.ChoNapTien = bat;
        _audit.Add(bat ? "Bật nạp tiền vào ví" : "Tắt nạp tiền vào ví", tenant.Ten);
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = bat ? "Đã bật. Khách nạp được tiền vào ví để rửa xe." : "Đã tắt nạp mới. Khách vẫn dùng được số tiền còn trong ví.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Chủ trạm đã thấy tiền về ngân hàng cho mã khách tự tạo (khi chưa nối SePay).</summary>
    [HttpPost, ValidateAntiForgeryToken, AllowWhenReadOnly, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> XacNhan(long id, CancellationToken ct)
    {
        var t = await _db.MoneyTopUps.AsNoTracking().Include(x => x.Customer).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (t == null) return NotFound();
        var r = await _wallet.TopUpAsync(t.CustomerId, Tid, t.SoTien, MoneyMethod.ChuyenKhoan, t.Ma, _tenant.UserId, TenToi, ct);
        if (!r.Ok) return Loi(r.Error);
        if (!r.Duplicate)
        {
            ZaloNotify.Customer(_db, Tid, t.CustomerId, ZaloKinds.ViTien, ZaloText.MoneyToppedUp(t.SoTien, await MoneyWallet.BalanceAsync(_db, t.CustomerId, Tid, ct)));
            _audit.Add("Xác nhận chuyển khoản nạp ví", $"{t.Customer!.SoDienThoai}: {MoneyWalletRules.Money(t.SoTien)} ({t.Ma})");
            await _db.SaveChangesAsync(ct);
        }
        TempData["Success"] = $"Đã nạp {MoneyWalletRules.Money(t.SoTien)} cho {t.Customer!.SoDienThoai}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken, AllowWhenReadOnly, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> TraLai(string? sdt, string? soTien, bool laChuyenKhoan, string? lyDo, string? ma, CancellationToken ct)
    {
        var phone = TextNormalizer.Phone(sdt);
        var c = phone == null ? null : await _db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.SoDienThoai == phone, ct);
        if (c == null) return Loi("Không tìm thấy khách.");
        if (PosRules.ParseVnd(soTien) is not { } tien) return Loi("Số tiền trả lại chưa đúng.", phone);
        var r = await _wallet.WithdrawAsync(c.Id, Tid, tien, laChuyenKhoan ? MoneyMethod.ChuyenKhoan : MoneyMethod.TienMat, ma ?? "", lyDo ?? "", TenToi, ct);
        if (!r.Ok) return Loi(r.Error, phone);
        if (!r.Duplicate)
        {
            ZaloNotify.Customer(_db, Tid, c.Id, ZaloKinds.ViTien, ZaloText.MoneyReturned(tien, await MoneyWallet.BalanceAsync(_db, c.Id, Tid, ct)));
            _audit.Add("Trả lại tiền ví khách", $"{phone}: {MoneyWalletRules.Money(tien)} – {lyDo}");
            await _db.SaveChangesAsync(ct);
        }
        TempData["Success"] = $"Đã ghi trả lại {MoneyWalletRules.Money(tien)} cho khách.";
        return RedirectToAction(nameof(Khach), new { sdt = phone });
    }

    [HttpPost, ValidateAntiForgeryToken, AllowWhenReadOnly, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> HuyNap(long id, CancellationToken ct)
    {
        var l = await _db.MoneyLedgers.AsNoTracking().Include(x => x.Customer).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (l == null) return NotFound();
        var r = await _wallet.VoidTopUpAsync(Tid, id, TenToi, ct);
        if (!r.Ok) return Loi(r.Error, l.Customer!.SoDienThoai);
        if (!r.Duplicate)
        {
            _audit.Add("Hủy lần nạp ví ghi nhầm", $"{l.Customer!.SoDienThoai}: {MoneyWalletRules.Money(l.SoTien)}, {l.NguoiThucHien} ghi");
            await _db.SaveChangesAsync(ct);
        }
        TempData["Success"] = "Đã hủy lần nạp.";
        return RedirectToAction(nameof(Khach), new { sdt = l.Customer!.SoDienThoai });
    }

    private IActionResult Loi(string? loi, string? sdt = null)
    {
        TempData["Error"] = loi ?? "Không thực hiện được. Vui lòng thử lại.";
        return sdt == null ? RedirectToAction(nameof(Index)) : RedirectToAction(nameof(Khach), new { sdt });
    }
}
