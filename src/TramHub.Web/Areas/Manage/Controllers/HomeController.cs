using TramHub.Core.CarWash;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.CarWash;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Web.Areas.Manage.Controllers;

[Area("Manage"), Authorize(Policy = Policies.NhanVienTram)]
public class HomeController : Controller
{
    private readonly AppDbContext _db;
    private readonly StationScope _scope;
    private readonly ModuleAccess _modules;
    private readonly CarWashOptions _cwOptions;
    private readonly CarWashPollCache _cwPoll;
    private readonly TimeProvider _clock;

    public HomeController(AppDbContext db, StationScope scope, ModuleAccess modules, CarWashOptions cwOptions, CarWashPollCache cwPoll, TimeProvider clock)
    {
        _db = db;
        _scope = scope;
        _modules = modules;
        _cwOptions = cwOptions;
        _cwPoll = cwPoll;
        _clock = clock;
    }

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var allowed = await _scope.AllowedStationIdsAsync();
        var sessions = _db.ChargingSessions.AsNoTracking();
        if (allowed != null) sessions = sessions.Where(s => allowed.Contains(s.StationId));

        var today = DateTime.Today;
        var from30 = today.AddDays(-29);
        // Ngày ghi nhận theo lúc kết thúc phiên (giống V-Green) — xem SessionDay.
        var last30 = (await sessions.Where(s => s.BatDau >= from30 - SessionDay.LuiLocBatDau)
                .Select(s => new { s.BatDau, s.Dung, s.KetThuc, s.Kwh, s.TongTien, s.ThieuKwh, s.TienPhatQuaGio, s.StationId })
                .ToListAsync(ct))
            .Select(s => new { Ngay = SessionDay.Of(s.BatDau, s.Dung, s.KetThuc), s.Kwh, s.TongTien, s.ThieuKwh, s.TienPhatQuaGio, s.StationId })
            .Where(s => s.Ngay >= from30)
            .ToList();

        var stations = await _scope.StationsAsync();
        var names = stations.ToDictionary(s => s.Id, s => s.TenTram);

        var vm = new DashboardViewModel
        {
            SoTram = stations.Count,
            PhienHomQua = last30.Count(s => s.Ngay == today.AddDays(-1)),
            KwhHomQua = last30.Where(s => s.Ngay == today.AddDays(-1)).Sum(s => s.Kwh),
            Phien30Ngay = last30.Count,
            Kwh30Ngay = last30.Sum(s => s.Kwh),
            Tien30Ngay = last30.Sum(s => (s.TongTien ?? 0) + s.TienPhatQuaGio),
            TienPhatQuaGio30Ngay = last30.Sum(s => s.TienPhatQuaGio + (s.ThieuKwh ? s.TongTien ?? 0 : 0)),
            SoPhienThieuKwh30Ngay = last30.Count(s => s.ThieuKwh),
            PhienMoiNhat = await sessions.MaxAsync(s => (DateTime?)s.BatDau, ct),
            LanNhapGanNhat = User.IsInRole(Roles.ChuDauTu)
                ? await _db.ImportBatches.AsNoTracking().OrderByDescending(b => b.ThoiGian).FirstOrDefaultAsync(ct)
                : null,
            TheoNgay = Enumerable.Range(0, 14)
                .Select(i => today.AddDays(-13 + i))
                .Select(d => new DayStat(d, last30.Count(s => s.Ngay == d), last30.Where(s => s.Ngay == d).Sum(s => s.Kwh)))
                .ToList(),
            TheoTram = last30.GroupBy(s => s.StationId)
                .Select(g => new StationStat(names.GetValueOrDefault(g.Key, "?"), g.Count(), g.Sum(x => x.Kwh)))
                .OrderByDescending(x => x.Kwh)
                .ToList(),
        };
        var claims = _db.PointClaims.AsNoTracking();
        if (allowed != null) claims = claims.Where(c => allowed.Contains(c.StationId));
        vm.PhieuTaiXeCanChon = await _db.DriverCharges
            .CountAsync(c => c.TrangThai == DriverChargeStatus.CanChon && (allowed == null || allowed.Contains(c.StationId)), ct);
        vm.PhieuCanXemLai = await claims.CountAsync(c => c.TrangThai == ClaimStatus.CanXemLai, ct);
        vm.PhieuChoDoiSoat = await claims.CountAsync(c => c.TrangThai == ClaimStatus.ChoDoiSoat, ct);

        if (await _modules.IsEnabledAsync(SourceModule.CarWash))
        {
            var now = _clock.GetLocalNow().DateTime;
            var baysQ = _db.CarWashBays.AsNoTracking().Where(b => b.DangHoatDong);
            var cwQ = _db.CarWashSessions.AsNoTracking();
            if (allowed != null)
            {
                baysQ = baysQ.Where(b => allowed.Contains(b.StationId));
                cwQ = cwQ.Where(s => allowed.Contains(s.StationId));
            }

            var bays = await baysQ.Select(b => new { b.Id, b.LanCuoiOnline }).ToListAsync(ct);
            var cw30 = await cwQ.Where(s => s.TaoLuc >= from30)
                .Select(s => new { s.BayId, s.TaoLuc, s.TrangThai, s.HinhThucThanhToan, s.SoTien, s.SoDiem, s.LedgerId, s.ChiPhiDienVnd, s.ChiPhiVatTuVnd })
                .ToListAsync(ct);

            var unpaidCutoff = now.Subtract(CarWashService.UnpaidRequestTimeout);
            var okAll30 = cw30.Where(s => s.TrangThai is CarWashSessionStatus.HoanThanh or CarWashSessionStatus.DangRua).ToList();
            var ok30 = okAll30.Where(s => s.HinhThucThanhToan != CarWashPaymentMethod.BatThu).ToList();
            var okToday = ok30.Where(s => s.TaoLuc.Date == today).ToList();

            vm.RuaXe = new CarWashDashboardSummary
            {
                TongKhoang = bays.Count,
                KhoangOnline = bays.Count(b => CarWashRules.IsOnline(_cwPoll.LastSeen(b.Id, b.LanCuoiOnline), now, _cwOptions.DeviceOnlineThreshold)),
                KhoangDangRua = cw30.Where(s => s.TrangThai == CarWashSessionStatus.DangRua).Select(s => s.BayId).Distinct().Count(),
                YeuCauChoThanhToan = cw30.Count(s => s.TrangThai == CarWashSessionStatus.ChoThanhToan && s.TaoLuc > unpaidCutoff),
                LuotHomNay = okToday.Count,
                DoanhThuHomNay = okToday.Sum(s => s.SoTien),
                DiemHomNay = cw30.Where(s => s.TaoLuc.Date == today && s.LedgerId != null).Sum(s => s.SoDiem),
                Luot30Ngay = ok30.Count,
                DoanhThu30Ngay = ok30.Sum(s => s.SoTien),
                ChiPhi30Ngay = okAll30.Sum(s => s.ChiPhiDienVnd + s.ChiPhiVatTuVnd),
                Diem30Ngay = cw30.Where(s => s.LedgerId != null).Sum(s => s.SoDiem),
            };
        }

        if (User.IsInRole(Roles.ChuDauTu) && _db.CurrentTenantId is int tid)
        {
            var steps = await Onboarding.StepsAsync(_db, tid, ct);
            if (steps.Any(s => !s.Xong)) vm.KhoiDau = steps;
        }
        return View(vm);
    }

    /// <summary>Hướng dẫn khởi đầu cho chủ trạm mới (trang đầu tiên sau khi tự đăng ký).</summary>
    [HttpGet("/Manage/BatDau"), Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> BatDau(CancellationToken ct)
    {
        if (_db.CurrentTenantId is not int tid) return RedirectToAction(nameof(Index));
        var ten = await _db.Tenants.Where(t => t.Id == tid).Select(t => t.Ten).FirstAsync(ct);
        return View(new BatDauViewModel { TenChuDauTu = ten, Steps = await Onboarding.StepsAsync(_db, tid, ct) });
    }
}
