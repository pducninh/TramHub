using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Loyalty;
using TramHub.Core.CarWash;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Text;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.CarWash;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Loyalty;
using TramHub.Infrastructure.Shared.Wallet;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;

namespace TramHub.Web.Controllers;

/// <summary>
/// Các đường dẫn đích (Deep-Link) gắn trực tiếp vào Menu của Zalo OA từng chủ đầu tư:
/// - /s/{tenantSlug}         : Tích điểm sạc
/// - /s/{tenantSlug}/rewards : Đổi quà / Gọi món
/// - /s/{tenantSlug}/carwash : Rửa xe tự động
/// </summary>
[AllowAnonymous]
public class ZaloAppController : Controller
{
    private readonly SystemDbFactory _dbf;
    private readonly CarWashService _carWash;
    private readonly CarWashOptions _carWashOptions;

    public ZaloAppController(SystemDbFactory dbf, CarWashService carWash, CarWashOptions carWashOptions)
    {
        _dbf = dbf;
        _carWash = carWash;
        _carWashOptions = carWashOptions;
    }

    [HttpGet("/s/{tenantSlug}")]
    public async Task<IActionResult> TichDiem(string tenantSlug, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var tenant = await FindTenantAsync(db, tenantSlug, ct);
        if (tenant == null) return NotFoundTenant(tenantSlug);

        var customerId = await TryGetCustomerIdAsync();
        var shell = ZaloAppShell.From(tenant, "tich-diem", customerId != null);
        ViewData["ZaloShell"] = shell;

        var stations = await db.Stations.AsNoTracking()
            .Where(s => s.TenantId == tenant.Id && s.DangHoatDong)
            .OrderBy(s => s.TenTram)
            .ToListAsync(ct);

        string? phone = TempData["ZaloAppPhone"] as string;
        if (string.IsNullOrEmpty(phone) && customerId != null)
            phone = await db.Customers.Where(c => c.Id == customerId).Select(c => c.SoDienThoai).FirstOrDefaultAsync(ct);

        var rateRules = TenantModules.IsEnabled(tenant, SourceModule.Loyalty)
            ? await db.PointRateRules.AsNoTracking().ConHien(DateTime.Today)
                .Include(r => r.Station)
                .Where(r => r.TenantId == tenant.Id && r.DangBat)
                .OrderByDescending(r => r.DiemMoiKwh)
                .ThenBy(r => r.TuGio)
                .ToListAsync(ct)
            : new();

        var vm = new ZaloAppTichDiemViewModel
        {
            Shell = shell,
            TramHoatDong = stations,
            MaTram = stations.Count == 1 ? stations[0].MaTram : null,
            TenTram = stations.Count == 1 ? stations[0].TenTram : null,
            SoDienThoai = phone,
            Loi = TempData["ZaloAppError"] as string,
            KhungGioUuDai = rateRules,
        };
        return View(vm);
    }

    [HttpGet("/s/{tenantSlug}/rewards")]
    public async Task<IActionResult> Rewards(string tenantSlug, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var tenant = await FindTenantAsync(db, tenantSlug, ct);
        if (tenant == null) return NotFoundTenant(tenantSlug);

        var customerId = await TryGetCustomerIdAsync();
        var shell = ZaloAppShell.From(tenant, "rewards", customerId != null);
        ViewData["ZaloShell"] = shell;

        var vm = new ZaloAppRewardsViewModel
        {
            Shell = shell,
            DaDangNhap = customerId != null,
            Qua = TenantModules.IsEnabled(tenant, SourceModule.Loyalty)
                ? await LoyaltyCatalog.OpenRewards(db, tenant.Id).ToListAsync(ct)
                : new(),
        };

        ViewData[RewardPlaces.ViewDataKey] = await RewardPlaces.LoadAsync(db, vm.Qua.Select(q => q.QuanId), ct);

        if (shell.EnablePos)
        {
            var setting = await TramHub.Infrastructure.Pos.PosService.SettingAsync(db, tenant.Id, ct);
            vm.GiaTriMotDiemVnd = setting.GiaTriMotDiemVnd;
            vm.Mon = await db.PosProducts.AsNoTracking().Include(p => p.Station).Include(p => p.Shop).ThenInclude(s => s!.Station)
                .Where(p => p.TenantId == tenant.Id && p.DangBan && (p.StationId == null || p.Station!.DangHoatDong)
                            && (p.ShopId == null || (p.Shop!.DangHoatDong && p.Shop.Station!.DangHoatDong)))
                .OrderBy(p => p.Nhom).ThenBy(p => p.ThuTu).ThenBy(p => p.Ten).ToListAsync(ct);
            if (setting.ChoGoiMonTaiXe && TramHub.Core.Shared.Billing.SubscriptionRules.Evaluate(tenant, DateTime.Now).ChoDichVu)
                vm.TramGoiMon = await db.Stations.AsNoTracking()
                    .Where(s => s.TenantId == tenant.Id && s.DangHoatDong).OrderBy(s => s.TenTram).ToListAsync(ct);
        }

        if (customerId is int cid)
        {
            vm.SoDu = await WalletLedger.AvailableAsync(db, cid, tenant.Id);
            vm.SoDienThoai = await db.Customers.Where(c => c.Id == cid).Select(c => c.SoDienThoai).FirstOrDefaultAsync(ct);
        }

        return View(vm);
    }

    [HttpGet("/s/{tenantSlug}/carwash")]
    public async Task<IActionResult> CarWash(string tenantSlug, string? khoang = null, string? luot = null, CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var tenant = await FindTenantAsync(db, tenantSlug, ct);
        if (tenant == null) return NotFoundTenant(tenantSlug);

        var customerId = await TryGetCustomerIdAsync();
        var shell = ZaloAppShell.From(tenant, "carwash", customerId != null);
        ViewData["ZaloShell"] = shell;

        var vm = new ZaloAppCarWashViewModel
        {
            Shell = shell,
            DaDangNhap = customerId != null,
            HoldTimeoutSeconds = (int)_carWashOptions.HoldTimeout.TotalSeconds,
            Loi = TempData["CarWashError"] as string,
            SelectedBayCode = CarWashRules.NormalizeDeviceCode(khoang),
        };

        if (TenantModules.IsAvailable(tenant, SourceModule.CarWash))
        {
            vm.TramHoatDong = await db.Stations.AsNoTracking()
                .Where(s => s.TenantId == tenant.Id && s.DangHoatDong)
                .OrderBy(s => s.TenTram)
                .ToListAsync(ct);

            vm.Khoang = await _carWash.GetActiveBaysForTenantAsync(tenant.Id, ct);
            vm.Goi = await _carWash.GetOpenPackagesForTenantAsync(tenant.Id, ct);
            vm.Setting = await _carWash.GetTenantSettingAsync(tenant.Id, ct);

            // Ưu tiên chọn sẵn khoang từ mã QR (?khoang=...) hoặc tự chọn nếu chỉ có 1 khoang sẵn sàng.
            if (vm.SelectedBayCode != null)
            {
                var matched = vm.Khoang.FirstOrDefault(k => k.MaThietBi == vm.SelectedBayCode && k.Online && !k.DangBan);
                if (matched != null) vm.SelectedBayId = matched.Id;
            }
            if (vm.SelectedBayId == null)
            {
                var ready = vm.Khoang.Where(k => k.Online && !k.DangBan).ToList();
                if (ready.Count == 1) vm.SelectedBayId = ready[0].Id;
            }

            if (customerId is int cid)
            {
                vm.SoDu = await WalletLedger.AvailableAsync(db, cid, tenant.Id, ct);
                vm.SoDuTien = await MoneyWallet.AvailableAsync(db, cid, tenant.Id, DateTime.Now, ct);
            }
            vm.ChoNapTien = MoneyWalletRules.ChoNap(tenant, DateTime.Now);

            var selectedStationId = vm.SelectedBayId != null
                ? vm.Khoang.FirstOrDefault(k => k.Id == vm.SelectedBayId)?.StationId
                : vm.Khoang.FirstOrDefault()?.StationId;
            var promoOverview = await _carWash.GetCustomerPromoOverviewAsync(tenant.Id, customerId, selectedStationId, vm.Goi, ct);
            vm.KhuyenMaiDangBat = promoOverview.ActivePromotions;
            vm.TienDoTichLuot = promoOverview.StampProgress;
            vm.UuDaiTheoGoi = promoOverview.BestByPackage;

            if (!string.IsNullOrWhiteSpace(luot))
            {
                vm.ActiveSession = await _carWash.GetCustomerSessionStatusAsync(tenant.Id, customerId, luot, ct);
            }
            else if (customerId is int loggedCid)
            {
                var conBatDuoc = DateTime.Now.Subtract(CarWashPaymentRules.HanBatMay);
                // Nếu khách đang có lượt rửa dở hoặc chờ thanh toán tại chuỗi này thì hiện lại màn hình theo dõi ngay.
                var runningCode = await db.CarWashSessions.AsNoTracking()
                    .Where(s => s.TenantId == tenant.Id && s.CustomerId == loggedCid &&
                                (s.TrangThai == CarWashSessionStatus.DangRua ||
                                 s.TrangThai == CarWashSessionStatus.ChoThietBi ||
                                 s.TrangThai == CarWashSessionStatus.ChoThanhToan ||
                                 // đã trả tiền nhưng máy chưa chạy — khớp CarWashPaymentRules.CoTheBatMay
                                 (s.NhanTienLuc > conBatDuoc && s.BatDauLuc == null &&
                                  (s.TrangThai == CarWashSessionStatus.QuaHan || s.TrangThai == CarWashSessionStatus.ThatBai))))
                    .OrderByDescending(s => s.Id)
                    .Select(s => s.MaLuot)
                    .FirstOrDefaultAsync(ct);
                if (runningCode != null)
                    vm.ActiveSession = await _carWash.GetCustomerSessionStatusAsync(tenant.Id, loggedCid, runningCode, ct);
            }

            if (!string.IsNullOrEmpty(vm.ActiveSession?.VietQrPayload))
                vm.ActiveVietQrDataUri = QrImage.DataUri(vm.ActiveSession.VietQrPayload, 7);
        }

        return View(vm);
    }

    [HttpPost("/s/{tenantSlug}/carwash/bat-dau"), ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Public)]
    public async Task<IActionResult> CarWashStart(
        string tenantSlug,
        int bayId,
        int packageId,
        string? paymentMode = "diem",
        int? soDiemMuonDung = null,
        string? khoang = null,
        CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var tenant = await FindTenantAsync(db, tenantSlug, ct);
        if (tenant == null) return NotFoundTenant(tenantSlug);
        if (!TenantModules.IsAvailable(tenant, SourceModule.CarWash))
            return NotFound();

        var customerId = await TryGetCustomerIdAsync();
        var mode = (paymentMode ?? "diem").Trim().ToLowerInvariant();

        CarWashStartResult res;
        if (mode == "mien-phi")
        {
            if (customerId is not int cid)
            {
                var ret = $"/s/{tenant.Slug}/carwash" + (string.IsNullOrWhiteSpace(khoang) ? "" : $"?khoang={Uri.EscapeDataString(khoang)}");
                return Redirect($"/Khach/DangNhap?returnUrl={Uri.EscapeDataString(ret)}");
            }
            res = await _carWash.StartFreePromoAsync(cid, tenant.Id, bayId, packageId, ct);
        }
        else if (mode == "diem")
        {
            if (customerId is not int cid)
            {
                var ret = $"/s/{tenant.Slug}/carwash" + (string.IsNullOrWhiteSpace(khoang) ? "" : $"?khoang={Uri.EscapeDataString(khoang)}");
                return Redirect($"/Khach/DangNhap?returnUrl={Uri.EscapeDataString(ret)}");
            }
            res = await _carWash.StartByCustomerAsync(cid, tenant.Id, bayId, packageId, ct);
        }
        else if (mode == "vi-tien")
        {
            if (customerId is not int cid)
            {
                var ret = $"/s/{tenant.Slug}/carwash" + (string.IsNullOrWhiteSpace(khoang) ? "" : $"?khoang={Uri.EscapeDataString(khoang)}");
                return Redirect($"/Khach/DangNhap?returnUrl={Uri.EscapeDataString(ret)}");
            }
            res = await _carWash.StartByMoneyWalletAsync(cid, tenant.Id, bayId, packageId, ct: ct);
        }
        else if (mode is "hon-hop-qr" or "hon-hop-tien-mat")
        {
            if (customerId is not int cid)
            {
                var ret = $"/s/{tenant.Slug}/carwash" + (string.IsNullOrWhiteSpace(khoang) ? "" : $"?khoang={Uri.EscapeDataString(khoang)}");
                return Redirect($"/Khach/DangNhap?returnUrl={Uri.EscapeDataString(ret)}");
            }
            res = await _carWash.CreatePaymentRequestAsync(
                cid, tenant.Id, bayId, packageId,
                dungDiemHonHop: true,
                soDiemMuonDung: soDiemMuonDung,
                dungChuyenKhoanQr: mode == "hon-hop-qr",
                ct);
        }
        else
        {
            // Trả 100% tiền (VietQR hoặc Tiền mặt tại quầy) — khách vãng lai không cần đăng nhập vẫn dùng được!
            res = await _carWash.CreatePaymentRequestAsync(
                customerId, tenant.Id, bayId, packageId,
                dungDiemHonHop: false,
                soDiemMuonDung: null,
                dungChuyenKhoanQr: mode != "tien-mat",
                ct);
        }

        if (!res.Ok)
        {
            TempData["CarWashError"] = res.Error ?? "Không thể kích hoạt máy rửa xe.";
            return RedirectToAction(nameof(CarWash), new { tenantSlug = tenant.Slug, khoang });
        }

        return RedirectToAction(nameof(CarWash), new { tenantSlug = tenant.Slug, luot = res.MaLuot });
    }

    [HttpGet("/s/{tenantSlug}/carwash/trang-thai/{maLuot}")]
    public async Task<IActionResult> CarWashStatus(string tenantSlug, string maLuot, CancellationToken ct = default)
    {
        var customerId = await TryGetCustomerIdAsync();

        await using var db = _dbf.Create();
        var tenant = await FindTenantAsync(db, tenantSlug, ct);
        if (tenant == null) return NotFound();
        if (!TenantModules.IsAvailable(tenant, SourceModule.CarWash))
            return NotFound();

        var status = await _carWash.GetCustomerSessionStatusAsync(tenant.Id, customerId, maLuot, ct);
        if (status == null) return NotFound();

        int? soDu = customerId is int cid ? await WalletLedger.AvailableAsync(db, cid, tenant.Id, ct) : null;
        return Json(new
        {
            maLuot = status.MaLuot,
            trangThai = status.TrangThai,
            nhanTrangThai = status.NhanTrangThai,
            hinhThucThanhToan = status.HinhThucThanhToan,
            tenKhoang = status.TenKhoang,
            tenGoi = status.TenGoi,
            soDiem = status.SoDiem,
            soTien = status.SoTien,
            thoiLuongGiay = status.ThoiLuongGiay,
            conLaiGiay = status.ConLaiGiay,
            daKetThuc = status.DaKetThuc,
            lyDoLoi = status.LyDoLoi,
            mayDangChay = (int)status.MayDangChay,
            gioTungMay = status.GioTungMay?.Select(g => new { may = (int)g.May, ten = g.Ten, gioiHan = g.GioiHanGiay, conLai = g.ConLaiGiay }),
            daNhanTien = status.DaNhanTien,
            coTheBatMay = status.CoTheBatMay,
            soDu,
        });
    }

    /// <summary>Bật máy cho lượt đã nhận tiền chuyển khoản nhưng máy chưa chạy được (khoang bận, mất mạng).</summary>
    [HttpPost("/s/{tenantSlug}/carwash/bat-may/{maLuot}"), ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Public)]
    public async Task<IActionResult> CarWashStartPaid(string tenantSlug, string maLuot, CancellationToken ct = default)
    {
        var customerId = await TryGetCustomerIdAsync();
        await using var db = _dbf.Create();
        var tenant = await FindTenantAsync(db, tenantSlug, ct);
        if (tenant == null || !TenantModules.IsAvailable(tenant, SourceModule.CarWash)) return NotFound();

        var res = await _carWash.StartPaidByCustomerAsync(tenant.Id, customerId, maLuot, ct);
        if (!res.Ok) TempData["CarWashError"] = res.Error;
        return RedirectToAction(nameof(CarWash), new { tenantSlug = tenant.Slug, luot = maLuot });
    }

    /// <summary>Chọn máy trên điện thoại trong lượt đang rửa (0 = tạm dừng).</summary>
    [HttpPost("/s/{tenantSlug}/carwash/chon-may/{maLuot}"), ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.ChonMay)]
    public async Task<IActionResult> CarWashSelect(string tenantSlug, string maLuot, int may, CancellationToken ct = default)
    {
        var customerId = await TryGetCustomerIdAsync();
        await using var db = _dbf.Create();
        var tenant = await FindTenantAsync(db, tenantSlug, ct);
        if (tenant == null || !TenantModules.IsAvailable(tenant, SourceModule.CarWash)) return NotFound();

        var (ok, error) = await _carWash.SelectMachineAsync(tenant.Id, customerId, maLuot, (CarWashMachines)may, ct);
        return Json(new { ok, error });
    }

    private static async Task<Tenant?> FindTenantAsync(AppDbContext db, string tenantSlug, CancellationToken ct)
    {
        var slug = TextNormalizer.Slug(tenantSlug);
        if (string.IsNullOrEmpty(slug)) return null;
        return await db.Tenants.AsNoTracking()
            .FirstOrDefaultAsync(t => t.Slug == slug && t.DangHoatDong, ct);
    }

    private async Task<int?> TryGetCustomerIdAsync()
    {
        var auth = await HttpContext.AuthenticateAsync(CustomerAuth.Scheme);
        return auth.Succeeded && auth.Principal != null ? CustomerAuth.CustomerId(auth.Principal) : null;
    }

    private IActionResult NotFoundTenant(string tenantSlug)
    {
        Response.StatusCode = StatusCodes.Status404NotFound;
        return View("KhongTimThay", tenantSlug);
    }
}
