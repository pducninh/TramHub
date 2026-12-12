using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.CarWash;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;

namespace TramHub.Web.Areas.Manage.Controllers;

/// <summary>Lịch sử và giám sát các lượt rửa xe tự động (điểm, tiền mặt, VietQR, hỗn hợp).</summary>
[Area("Manage"), Authorize(Policy = Policies.NhanVienTram), RequireModule(SourceModule.CarWash)]
public class LuotRuaXeController : Controller
{
    private readonly AppDbContext _db;
    private readonly StationScope _scope;

    public LuotRuaXeController(AppDbContext db, StationScope scope)
    {
        _db = db;
        _scope = scope;
    }

    public async Task<IActionResult> Index(
        int? stationId,
        int? bayId,
        CarWashSessionStatus? trangThai,
        CarWashPaymentMethod? hinhThuc,
        DateTime? tuNgay,
        DateTime? denNgay,
        CancellationToken ct)
    {
        var allowed = await _scope.AllowedStationIdsAsync();
        var stations = await _scope.StationsAsync();

        var baysQuery = _db.CarWashBays.AsNoTracking().AsQueryable();
        if (allowed != null) baysQuery = baysQuery.Where(b => allowed.Contains(b.StationId));
        var bays = await baysQuery.OrderBy(b => b.TenKhoang).ToListAsync(ct);

        var q = _db.CarWashSessions.AsNoTracking()
            .Include(s => s.Station)
            .Include(s => s.Bay)
            .Include(s => s.Customer)
            .AsQueryable();

        if (allowed != null) q = q.Where(s => allowed.Contains(s.StationId));
        if (stationId != null) q = q.Where(s => s.StationId == stationId);
        if (bayId != null) q = q.Where(s => s.BayId == bayId);
        if (trangThai != null) q = q.Where(s => s.TrangThai == trangThai);
        if (hinhThuc != null) q = q.Where(s => s.HinhThucThanhToan == hinhThuc);
        if (tuNgay != null) q = q.Where(s => s.TaoLuc >= tuNgay.Value.Date);
        if (denNgay != null) q = q.Where(s => s.TaoLuc < denNgay.Value.Date.AddDays(1));

        var items = await q.OrderByDescending(s => s.Id).Take(200).ToListAsync(ct);

        var vm = new CarWashSessionFilterViewModel
        {
            StationId = stationId,
            BayId = bayId,
            TrangThai = trangThai,
            HinhThuc = hinhThuc,
            TuNgay = tuNgay,
            DenNgay = denNgay,
            Stations = stations,
            Bays = bays,
            Items = items,
            TongHoanThanh = items.Count(x => x.TrangThai == CarWashSessionStatus.HoanThanh),
            TongDoanhThu = items.Where(x => x.TrangThai is CarWashSessionStatus.DangRua or CarWashSessionStatus.HoanThanh).Sum(x => x.SoTien),
            TongDiemDaTru = items.Where(x => x.LedgerId != null).Sum(x => x.SoDiem),
            TongLoiHoacQuaHan = items.Count(x => x.TrangThai is CarWashSessionStatus.ThatBai or CarWashSessionStatus.QuaHan),
        };
        return View(vm);
    }
}
