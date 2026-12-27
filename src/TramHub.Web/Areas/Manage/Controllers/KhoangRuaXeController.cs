using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.CarWash;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Text;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.CarWash;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;

namespace TramHub.Web.Areas.Manage.Controllers;

/// <summary>Quản lý khoang / thiết bị rửa xe tự động ESP32: cấp khóa, duyệt thanh toán VietQR/tiền mặt bật máy, bật thử & dừng khẩn cấp.</summary>
[Area("Manage"), Authorize(Policy = Policies.NhanVienTram), RequireModule(SourceModule.CarWash)]
public class KhoangRuaXeController : Controller
{
    private readonly AppDbContext _db;
    private readonly StationScope _scope;
    private readonly ITenantContext _tenant;
    private readonly CarWashService _service;
    private readonly CarWashOptions _options;
    private readonly CarWashPollCache _poll;
    private readonly TimeProvider _clock;
    private readonly SiteOptions _site;
    private readonly AuditWriter _audit;

    public KhoangRuaXeController(
        AppDbContext db,
        StationScope scope,
        ITenantContext tenant,
        CarWashService service,
        CarWashOptions options,
        TimeProvider clock,
        SiteOptions site,
        AuditWriter audit,
        CarWashPollCache poll)
    {
        _db = db;
        _scope = scope;
        _tenant = tenant;
        _service = service;
        _options = options;
        _clock = clock;
        _site = site;
        _audit = audit;
        _poll = poll;
    }

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var allowed = await _scope.AllowedStationIdsAsync();
        var q = _db.CarWashBays.AsNoTracking().Include(b => b.Station).AsQueryable();
        if (allowed != null) q = q.Where(b => allowed.Contains(b.StationId));
        var bays = await q.OrderBy(b => b.Station!.TenTram).ThenBy(b => b.TenKhoang).ToListAsync(ct);

        var now = _clock.GetLocalNow().DateTime;
        var bayIds = bays.Select(b => b.Id).ToList();
        var activeSessions = bayIds.Count == 0
            ? new List<CarWashSession>()
            : await _db.CarWashSessions.AsNoTracking()
                .Where(s => bayIds.Contains(s.BayId) &&
                            (s.TrangThai == CarWashSessionStatus.DangRua ||
                             (s.TrangThai == CarWashSessionStatus.ChoThietBi && s.HetHanGiuDiemLuc > now)))
                .ToListAsync(ct);
        var byBay = activeSessions.GroupBy(s => s.BayId).ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Id).First());

        // Yêu cầu thanh toán Tiền / VietQR / Hỗn hợp đang chờ nhân viên đối chiếu duyệt bật máy.
        var unpaidCutoff = now.Subtract(CarWashService.UnpaidRequestTimeout);
        var paidCutoff = now.Subtract(CarWashPaymentRules.HanBatMay);
        var pendingQuery = _db.CarWashSessions.AsNoTracking()
            .Include(s => s.Bay)
            .Include(s => s.Station)
            .Include(s => s.Customer)
            .Where(s => (s.TrangThai == CarWashSessionStatus.ChoThanhToan && s.NhanTienLuc == null && s.TaoLuc > unpaidCutoff)
                // Đã nhận tiền qua SePay nhưng máy chưa chạy (khoang bận, mất mạng) — khớp CarWashPaymentRules.CoTheBatMay.
                || (s.NhanTienLuc > paidCutoff && s.BatDauLuc == null && (s.TrangThai == CarWashSessionStatus.ChoThanhToan
                    || s.TrangThai == CarWashSessionStatus.QuaHan || s.TrangThai == CarWashSessionStatus.ThatBai)));
        if (allowed != null) pendingQuery = pendingQuery.Where(s => allowed.Contains(s.StationId));
        var pendingPayments = await pendingQuery.OrderByDescending(s => s.Id).Take(30).ToListAsync(ct);

        var paidPackages = await _db.CarWashPackages.AsNoTracking()
            .Where(p => p.DangMo && p.GiaTien != null && p.GiaTien > 0)
            .OrderBy(p => p.ThuTu)
            .ThenBy(p => p.GiaTien)
            .ToListAsync(ct);

        var setting = await _db.CarWashSettings.AsNoTracking().FirstOrDefaultAsync(ct)
            ?? new CarWashSetting { ChoPhepThanhToanHonHop = true, GiaTriMotDiemVnd = 1000 };

        var tenantSlug = _tenant.TenantId is int tid
            ? await _db.Tenants.AsNoTracking().Where(t => t.Id == tid).Select(t => t.Slug).FirstOrDefaultAsync(ct)
            : null;

        // CSDL chỉ ghi "lần cuối trực tuyến" 30 giây/lần; mốc tức thời ở bộ nhớ (danh sách đọc AsNoTracking nên sửa tại chỗ được).
        foreach (var b in bays) b.LanCuoiOnline = _poll.LastSeen(b.Id, b.LanCuoiOnline);
        var items = bays.Select(b =>
        {
            byBay.TryGetValue(b.Id, out var active);
            var qrUrl = !string.IsNullOrWhiteSpace(tenantSlug)
                ? _site.Url($"/s/{tenantSlug}/carwash?khoang={Uri.EscapeDataString(b.MaThietBi)}")
                : null;
            return new CarWashBayListItem
            {
                Bay = b,
                TenTram = b.Station?.TenTram ?? "",
                Online = CarWashRules.IsOnline(b.LanCuoiOnline, now, _options.DeviceOnlineThreshold),
                ActiveSession = active,
                ConLaiGiay = active != null ? CarWashRules.RemainingWashSeconds(active, now) : 0,
                QrUrl = qrUrl,
                QrDataUri = qrUrl != null ? QrImage.DataUri(qrUrl, 6) : null,
            };
        }).ToList();

        var vm = new CarWashBayIndexViewModel
        {
            Bays = items,
            PendingPayments = pendingPayments,
            PaidPackages = paidPackages,
            Setting = setting,
            TenantSlug = tenantSlug,
            ApiPollUrl = _site.Url("/api/v1/iot/poll"),
            OnlineThresholdSeconds = (int)_options.DeviceOnlineThreshold.TotalSeconds,
            HoldTimeoutSeconds = (int)_options.HoldTimeout.TotalSeconds,
            CommandTtlSeconds = (int)_options.CommandTtl.TotalSeconds,
            NewDeviceId = TempData["NewDeviceId"] as string,
            NewDeviceSecret = TempData["NewDeviceSecret"] as string,
            NewDeviceName = TempData["NewDeviceName"] as string,
        };
        return View(vm);
    }

    [HttpGet, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Create()
    {
        var stations = await _scope.StationsAsync();
        return View("Form", new CarWashBayFormViewModel
        {
            Stations = stations,
            StationId = stations.FirstOrDefault()?.Id ?? 0,
            ThietBi = [CarWashMachines.MayRua],
        });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Create(CarWashBayFormViewModel vm, CancellationToken ct)
    {
        vm.Stations = await _scope.StationsAsync();
        var code = CarWashRules.NormalizeDeviceCode(vm.MaThietBi);
        if (code == null)
            ModelState.AddModelError(nameof(vm.MaThietBi), "Mã thiết bị gồm 3–32 ký tự chữ hoa, số, '-' hoặc '_' (VD: CW-01).");

        if (!vm.Stations.Any(s => s.Id == vm.StationId))
            ModelState.AddModelError(nameof(vm.StationId), "Vui lòng chọn trạm hợp lệ.");

        if (code != null && await _db.CarWashBays.IgnoreQueryFilters().AnyAsync(b => b.MaThietBi == code, ct))
            ModelState.AddModelError(nameof(vm.MaThietBi), $"Mã thiết bị \"{code}\" đã được sử dụng. Vui lòng chọn mã khác.");

        var thietBi = CarWashMachineRules.Combine(vm.ThietBi, CarWashMachineRules.KhachChon | CarWashMachines.DenKhoang);
        if ((thietBi & CarWashMachineRules.KhachChon) == 0)
            ModelState.AddModelError(nameof(vm.ThietBi), "Chọn ít nhất một máy cho khách dùng.");

        if (!ModelState.IsValid) return View("Form", vm);

        var secret = CarWashRules.GenerateDeviceSecret();
        var bay = new CarWashBay
        {
            StationId = vm.StationId,
            MaThietBi = code!,
            TenKhoang = vm.TenKhoang.Trim(),
            MoTa = string.IsNullOrWhiteSpace(vm.MoTa) ? null : vm.MoTa.Trim(),
            ThietBi = thietBi,
            DeviceSecretHash = CarWashRules.HashDeviceSecret(secret),
            DangHoatDong = vm.DangHoatDong,
            NgayTao = DateTime.Now,
        };
        _db.CarWashBays.Add(bay);
        _audit.Add("Thêm khoang rửa xe IoT", $"{bay.TenKhoang} ({bay.MaThietBi})");
        await _db.SaveChangesAsync(ct);

        TempData["NewDeviceId"] = bay.MaThietBi;
        TempData["NewDeviceSecret"] = secret;
        TempData["NewDeviceName"] = bay.TenKhoang;
        TempData["Success"] = $"Đã thêm {bay.TenKhoang}. Hãy sao chép khóa bí mật bên dưới nạp cho ESP32 (chỉ hiện một lần).";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var bay = await _db.CarWashBays.FindAsync([id], ct);
        if (bay == null) return NotFound();

        return View("Form", new CarWashBayFormViewModel
        {
            Id = bay.Id,
            StationId = bay.StationId,
            MaThietBi = bay.MaThietBi,
            TenKhoang = bay.TenKhoang,
            MoTa = bay.MoTa,
            ThietBi = CarWashMachineRules.Split(bay.ThietBi).ToList(),
            DangHoatDong = bay.DangHoatDong,
            Stations = await _scope.StationsAsync(),
        });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Edit(int id, CarWashBayFormViewModel vm, CancellationToken ct)
    {
        var bay = await _db.CarWashBays.FindAsync([id], ct);
        if (bay == null) return NotFound();

        vm.Stations = await _scope.StationsAsync();
        var code = CarWashRules.NormalizeDeviceCode(vm.MaThietBi);
        if (code == null)
            ModelState.AddModelError(nameof(vm.MaThietBi), "Mã thiết bị gồm 3–32 ký tự chữ hoa, số, '-' hoặc '_'.");
        if (!vm.Stations.Any(s => s.Id == vm.StationId))
            ModelState.AddModelError(nameof(vm.StationId), "Vui lòng chọn trạm hợp lệ.");
        if (code != null && await _db.CarWashBays.IgnoreQueryFilters().AnyAsync(b => b.Id != id && b.MaThietBi == code, ct))
            ModelState.AddModelError(nameof(vm.MaThietBi), $"Mã thiết bị \"{code}\" đã được sử dụng.");

        var thietBi = CarWashMachineRules.Combine(vm.ThietBi, CarWashMachineRules.KhachChon | CarWashMachines.DenKhoang);
        if ((thietBi & CarWashMachineRules.KhachChon) == 0)
            ModelState.AddModelError(nameof(vm.ThietBi), "Chọn ít nhất một máy cho khách dùng.");

        if (!ModelState.IsValid) return View("Form", vm);

        bay.StationId = vm.StationId;
        bay.MaThietBi = code!;
        bay.TenKhoang = vm.TenKhoang.Trim();
        bay.MoTa = string.IsNullOrWhiteSpace(vm.MoTa) ? null : vm.MoTa.Trim();
        bay.ThietBi = thietBi;
        bay.DangHoatDong = vm.DangHoatDong;
        _audit.Add("Cập nhật khoang rửa xe IoT", $"{bay.TenKhoang} ({bay.MaThietBi}) · {CarWashMachineRules.Labels(bay.ThietBi)}");
        await _db.SaveChangesAsync(ct);

        TempData["Success"] = $"Đã lưu khoang {bay.TenKhoang}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Toggle(int id, CancellationToken ct)
    {
        var bay = await _db.CarWashBays.FindAsync([id], ct);
        if (bay == null) return NotFound();

        bay.DangHoatDong = !bay.DangHoatDong;
        _audit.Add(bay.DangHoatDong ? "Bật khoang rửa xe" : "Tạm ngưng khoang rửa xe", $"{bay.TenKhoang} ({bay.MaThietBi})");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = bay.DangHoatDong ? $"Đã mở lại {bay.TenKhoang}." : $"Đã tạm ngưng {bay.TenKhoang}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> RotateKey(int id, CancellationToken ct)
    {
        var bay = await _db.CarWashBays.FindAsync([id], ct);
        if (bay == null) return NotFound();

        var secret = CarWashRules.GenerateDeviceSecret();
        bay.DeviceSecretHash = CarWashRules.HashDeviceSecret(secret);
        _audit.Add("Cấp lại khóa thiết bị rửa xe", $"{bay.TenKhoang} ({bay.MaThietBi})");
        await _db.SaveChangesAsync(ct);

        TempData["NewDeviceId"] = bay.MaThietBi;
        TempData["NewDeviceSecret"] = secret;
        TempData["NewDeviceName"] = bay.TenKhoang;
        TempData["Success"] = $"Đã cấp khóa mới cho {bay.TenKhoang}. Khóa cũ lập tức hết hiệu lực.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Duyệt yêu cầu khách đã chuyển khoản VietQR / trả tiền mặt → gửi lệnh bật máy ngay.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DuyetThanhToan(long sessionId, string? kieuThu = null, CancellationToken ct = default)
    {
        var session = await _db.CarWashSessions.AsNoTracking().Include(s => s.Bay).FirstOrDefaultAsync(s => s.Id == sessionId, ct);
        if (session == null) return NotFound();
        var allowed = await _scope.AllowedStationIdsAsync();
        if (allowed != null && !allowed.Contains(session.StationId)) return Forbid();

        CarWashPaymentMethod? overrideCash = kieuThu switch
        {
            "tien-mat" => CarWashPaymentMethod.TienMat,
            "qr" => CarWashPaymentMethod.ChuyenKhoanQr,
            _ => null,
        };

        var tid = _tenant.TenantId ?? session.TenantId;
        var actor = User.FindFirst(AppClaims.HoTen)?.Value ?? User.Identity?.Name ?? "Quản trị";
        var res = await _service.ApprovePaymentRequestAsync(tid, sessionId, actor, overrideCash, ct, _tenant.UserId);
        if (!res.Ok)
        {
            TempData["Error"] = res.Error;
            return RedirectToAction(nameof(Index));
        }

        _audit.Add("Duyệt thu tiền & bật máy rửa xe",
            $"{session.MaLuot} · {session.Bay?.TenKhoang} · {CarWashRules.FormatMoney(session.SoTien)}" +
            (session.SoDiem > 0 ? $" + {session.SoDiem:N0} điểm" : ""));
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã xác nhận thu tiền và gửi lệnh bật {session.Bay?.TenKhoang} (mã {session.MaLuot}).";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> HuyThanhToan(long sessionId, CancellationToken ct)
    {
        var session = await _db.CarWashSessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sessionId, ct);
        if (session == null) return NotFound();
        var allowed = await _scope.AllowedStationIdsAsync();
        if (allowed != null && !allowed.Contains(session.StationId)) return Forbid();

        var tid = _tenant.TenantId ?? session.TenantId;
        var actor = User.FindFirst(AppClaims.HoTen)?.Value ?? User.Identity?.Name ?? "Quản trị";
        var (ok, msg) = await _service.CancelPaymentRequestAsync(tid, sessionId, actor, ct: ct);
        if (!ok) TempData["Error"] = msg;
        else
        {
            _audit.Add("Hủy yêu cầu thanh toán rửa xe", session.MaLuot);
            await _db.SaveChangesAsync(ct);
            TempData["Success"] = msg;
        }
        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Nhân viên thu tiền trực tiếp tại quầy (tiền mặt / CK) và bật máy ngay; khách không cần tài khoản.
    /// Trừ điểm bắt buộc khách đọc mã OTP — số điện thoại nhân viên gõ chỉ để ghi lượt rửa cho khách.
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ThuTienBatMay(
        int bayId,
        int packageId,
        bool laChuyenKhoan = false,
        string? customerPhone = null,
        bool dungDiemHonHop = false,
        string? otp = null,
        string? ghiChu = null,
        bool truViTien = false,
        [FromServices] OtpService? otpService = null,
        CancellationToken ct = default)
    {
        var bay = await _db.CarWashBays.AsNoTracking().FirstOrDefaultAsync(b => b.Id == bayId, ct);
        if (bay == null) return NotFound();
        var allowed = await _scope.AllowedStationIdsAsync();
        if (allowed != null && !allowed.Contains(bay.StationId)) return Forbid();

        var tid = _tenant.TenantId ?? bay.TenantId;
        var actor = User.FindFirst(AppClaims.HoTen)?.Value ?? User.Identity?.Name ?? "Quản trị";
        int? daXacMinh = null;
        if (dungDiemHonHop || truViTien)
        {
            var phone = TextNormalizer.Phone(customerPhone);
            var v = phone == null ? null : await otpService!.VerifyAsync(phone, otp);
            if (v is not { Ok: true })
            {
                TempData["Error"] = v?.Error ?? "Nhập số điện thoại của khách để trừ điểm hoặc trừ ví.";
                return RedirectToAction(nameof(Index));
            }
            daXacMinh = v.Value!.Id;
        }
        var res = truViTien
            ? await _service.StartByMoneyWalletAsync(daXacMinh!.Value, tid, bayId, packageId, actor, ghiChu, ct)
            : await _service.StartPaidAtCounterAsync(tid, bayId, packageId, laChuyenKhoan, customerPhone, dungDiemHonHop, actor, ct,
                daXacMinh, _tenant.UserId, ghiChu);
        if (!res.Ok)
        {
            TempData["Error"] = res.Error;
            return RedirectToAction(nameof(Index));
        }

        _audit.Add(truViTien ? "Trừ ví tiền khách & bật máy rửa xe" : "Thu tiền tại quầy & bật máy rửa xe", $"{bay.TenKhoang} ({bay.MaThietBi}) – mã {res.MaLuot}");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"{(truViTien ? "Trả bằng ví của khách, KHÔNG thu tiền mặt. Đã" : "Đã thu tiền và")} gửi lệnh bật {bay.TenKhoang} (mã {res.MaLuot}).";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> BatThu(int id, int giay = 30, CancellationToken ct = default)
    {
        var bay = await _db.CarWashBays.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct);
        if (bay == null) return NotFound();
        var allowed = await _scope.AllowedStationIdsAsync();
        if (allowed != null && !allowed.Contains(bay.StationId)) return Forbid();

        var tid = _tenant.TenantId ?? bay.TenantId;
        var actor = User.FindFirst(AppClaims.HoTen)?.Value ?? User.Identity?.Name ?? "Quản trị";
        var res = await _service.StartManualAsync(tid, bay.Id, giay, $"Bật thử {CarWashRules.FormatDuration(giay)}", actor, ct,
            gioiHanSoLan: !User.IsInRole(Roles.ChuDauTu));
        if (!res.Ok)
        {
            TempData["Error"] = res.Error;
            return RedirectToAction(nameof(Index));
        }

        _audit.Add("Bật thử máy rửa xe", $"{bay.TenKhoang} ({bay.MaThietBi}) – {giay}s – mã {res.MaLuot}");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã gửi lệnh bật thử {bay.TenKhoang} ({giay} giây, mã {res.MaLuot}).";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DungKhanCap(int id, CancellationToken ct)
    {
        var bay = await _db.CarWashBays.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct);
        if (bay == null) return NotFound();
        var allowed = await _scope.AllowedStationIdsAsync();
        if (allowed != null && !allowed.Contains(bay.StationId)) return Forbid();

        var tid = _tenant.TenantId ?? bay.TenantId;
        var actor = User.FindFirst(AppClaims.HoTen)?.Value ?? User.Identity?.Name ?? "Quản trị";
        var (ok, msg) = await _service.RequestEmergencyStopAsync(tid, bay.Id, actor, ct: ct);
        if (!ok)
        {
            TempData["Error"] = msg;
            return RedirectToAction(nameof(Index));
        }

        _audit.Add("Dừng khẩn cấp máy rửa xe", $"{bay.TenKhoang} ({bay.MaThietBi})");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = msg;
        return RedirectToAction(nameof(Index));
    }
}
