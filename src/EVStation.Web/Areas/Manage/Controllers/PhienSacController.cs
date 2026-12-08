using EVStation.Infrastructure.Data;
using EVStation.Web.Infrastructure;
using EVStation.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using EVStation.Core.Shared.Wallet;

namespace EVStation.Web.Areas.Manage.Controllers;

[Area("Manage"), Authorize(Policy = Policies.NhanVienTram), RequireModule(SourceModule.Loyalty)]
public class PhienSacController : Controller
{
    private readonly AppDbContext _db;
    private readonly StationScope _scope;

    public PhienSacController(AppDbContext db, StationScope scope)
    {
        _db = db;
        _scope = scope;
    }

    public async Task<IActionResult> Index([FromQuery] SessionFilter loc)
    {
        loc.TuNgay ??= DateTime.Today.AddDays(-6);
        loc.DenNgay ??= DateTime.Today;
        if (loc.Trang < 1) loc.Trang = 1;

        var trams = await _scope.StationsAsync();
        var allowedIds = trams.Select(t => t.Id).ToList();

        var q = _db.ChargingSessions.AsNoTracking().Where(s => allowedIds.Contains(s.StationId));
        var to = loc.DenNgay.Value.Date.AddDays(1);
        q = q.Where(s => s.BatDau >= loc.TuNgay.Value.Date && s.BatDau < to);
        if (loc.TramId is int tid) q = q.Where(s => s.StationId == tid);
        if (!string.IsNullOrWhiteSpace(loc.Tim))
        {
            var k = loc.Tim.Trim().ToLower();
            q = q.Where(s => s.MaPhien.StartsWith(k) || (s.Model != null && s.Model.Contains(k)));
        }

        var totals = await q.GroupBy(_ => 1)
            .Select(g => new { N = g.Count(), Kwh = g.Sum(x => x.Kwh), Tien = g.Sum(x => x.TongTien ?? 0) })
            .FirstOrDefaultAsync();

        var vm = new SessionListViewModel
        {
            Loc = loc,
            Trams = trams,
            TongSo = totals?.N ?? 0,
            TongKwh = totals?.Kwh ?? 0,
            TongTien = totals?.Tien ?? 0,
        };
        vm.SoTrang = Math.Max(1, (int)Math.Ceiling(vm.TongSo / (double)SessionListViewModel.PageSize));
        if (loc.Trang > vm.SoTrang) loc.Trang = vm.SoTrang;
        vm.Items = await q.Include(s => s.Station)
            .OrderByDescending(s => s.BatDau)
            .Skip((loc.Trang - 1) * SessionListViewModel.PageSize)
            .Take(SessionListViewModel.PageSize)
            .ToListAsync();
        return View(vm);
    }
}
