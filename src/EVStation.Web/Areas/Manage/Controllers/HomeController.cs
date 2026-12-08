using EVStation.Infrastructure.Data;
using EVStation.Web.Infrastructure;
using EVStation.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using EVStation.Core.Shared;
using EVStation.Core.Loyalty;

namespace EVStation.Web.Areas.Manage.Controllers;

[Area("Manage"), Authorize(Policy = Policies.NhanVienTram)]
public class HomeController : Controller
{
    private readonly AppDbContext _db;
    private readonly StationScope _scope;

    public HomeController(AppDbContext db, StationScope scope)
    {
        _db = db;
        _scope = scope;
    }

    public async Task<IActionResult> Index()
    {
        var allowed = await _scope.AllowedStationIdsAsync();
        var sessions = _db.ChargingSessions.AsNoTracking();
        if (allowed != null) sessions = sessions.Where(s => allowed.Contains(s.StationId));

        var today = DateTime.Today;
        var from30 = today.AddDays(-29);
        var last30 = await sessions.Where(s => s.BatDau >= from30)
            .Select(s => new { s.BatDau, s.Kwh, s.TongTien, s.StationId })
            .ToListAsync();

        var stations = await _scope.StationsAsync();
        var names = stations.ToDictionary(s => s.Id, s => s.TenTram);

        var vm = new DashboardViewModel
        {
            SoTram = stations.Count,
            PhienHomQua = last30.Count(s => s.BatDau.Date == today.AddDays(-1)),
            KwhHomQua = last30.Where(s => s.BatDau.Date == today.AddDays(-1)).Sum(s => s.Kwh),
            Phien30Ngay = last30.Count,
            Kwh30Ngay = last30.Sum(s => s.Kwh),
            Tien30Ngay = last30.Sum(s => s.TongTien ?? 0),
            PhienMoiNhat = await sessions.MaxAsync(s => (DateTime?)s.BatDau),
            LanNhapGanNhat = User.IsInRole(Roles.ChuDauTu)
                ? await _db.ImportBatches.AsNoTracking().OrderByDescending(b => b.ThoiGian).FirstOrDefaultAsync()
                : null,
            TheoNgay = Enumerable.Range(0, 14)
                .Select(i => today.AddDays(-13 + i))
                .Select(d => new DayStat(d, last30.Count(s => s.BatDau.Date == d), last30.Where(s => s.BatDau.Date == d).Sum(s => s.Kwh)))
                .ToList(),
            TheoTram = last30.GroupBy(s => s.StationId)
                .Select(g => new StationStat(names.GetValueOrDefault(g.Key, "?"), g.Count(), g.Sum(x => x.Kwh)))
                .OrderByDescending(x => x.Kwh)
                .ToList(),
        };
        var claims = _db.PointClaims.AsNoTracking();
        if (allowed != null) claims = claims.Where(c => allowed.Contains(c.StationId));
        vm.PhieuCanXemLai = await claims.CountAsync(c => c.TrangThai == ClaimStatus.CanXemLai);
        vm.PhieuChoDoiSoat = await claims.CountAsync(c => c.TrangThai == ClaimStatus.ChoDoiSoat);
        return View(vm);
    }
}
