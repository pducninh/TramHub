using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.CarWash;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;

namespace TramHub.Web.Areas.Manage.Controllers;

/// <summary>Dashboard thống kê doanh thu, lượt rửa, điểm tiêu, hiệu suất khoang/gói và xuất Excel.</summary>
[Area("Manage"), Authorize(Policy = Policies.NhanVienTram), RequireModule(SourceModule.CarWash)]
public class ThongKeRuaXeController : Controller
{
    private readonly AppDbContext _db;
    private readonly StationScope _scope;

    public ThongKeRuaXeController(AppDbContext db, StationScope scope)
    {
        _db = db;
        _scope = scope;
    }

    public async Task<IActionResult> Index(
        string? preset = null,
        DateTime? tuNgay = null,
        DateTime? denNgay = null,
        int? stationId = null,
        CancellationToken ct = default)
    {
        var (from, to, resolvedPreset) = ResolveRange(preset, tuNgay, denNgay);
        var stations = await _scope.StationsAsync();
        var rows = await LoadRowsAsync(from, to, stationId, ct);
        var report = CarWashStats.Build(rows, from, to);

        var vm = new CarWashStatsViewModel
        {
            Preset = resolvedPreset,
            TuNgay = from,
            DenNgay = to,
            StationId = stationId,
            Stations = stations,
            Report = report,
        };
        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> XuatExcel(
        string? preset = null,
        DateTime? tuNgay = null,
        DateTime? denNgay = null,
        int? stationId = null,
        CancellationToken ct = default)
    {
        var (from, to, _) = ResolveRange(preset, tuNgay, denNgay);
        var stations = await _scope.StationsAsync();
        var stationName = stationId != null ? stations.FirstOrDefault(s => s.Id == stationId)?.TenTram : null;
        var rows = await LoadRowsAsync(from, to, stationId, ct);
        var report = CarWashStats.Build(rows, from, to);
        var bytes = CarWashStats.ExportExcel(report, rows, stationName);
        var fileName = $"thong-ke-rua-xe-{from:yyyyMMdd}-{to:yyyyMMdd}.xlsx";
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
    }

    private async Task<List<CarWashStatRow>> LoadRowsAsync(DateTime from, DateTime to, int? stationId, CancellationToken ct)
    {
        var allowed = await _scope.AllowedStationIdsAsync();
        var toExclusive = to.Date.AddDays(1);

        var q = _db.CarWashSessions.AsNoTracking()
            .Where(s => s.TaoLuc >= from.Date && s.TaoLuc < toExclusive);

        if (allowed != null) q = q.Where(s => allowed.Contains(s.StationId));
        if (stationId != null) q = q.Where(s => s.StationId == stationId);

        return await q.OrderByDescending(s => s.Id)
            .Select(s => new CarWashStatRow(
                s.TaoLuc,
                s.MaLuot,
                s.TrangThai,
                s.HinhThucThanhToan,
                s.SoTien,
                s.SoDiem,
                s.LedgerId,
                s.ThoiLuongGiay,
                s.BayId,
                s.Bay != null ? s.Bay.TenKhoang : "?",
                s.Station != null ? s.Station.TenTram : "?",
                s.TenGoi,
                s.Customer != null ? (s.Customer.SoDienThoai + (s.Customer.HoTen != null ? " – " + s.Customer.HoTen : "")) : s.NguoiKichHoat,
                s.LyDoLoi,
                s.DienDuKienKwh,
                s.ChiPhiDienVnd,
                s.ChiPhiVatTuVnd,
                s.CustomerId,
                s.Customer != null ? s.Customer.SoDienThoai : null,
                s.Customer != null ? s.Customer.HoTen : null,
                s.Customer != null ? s.Customer.BienSo : null,
                s.TenKhuyenMai,
                s.SoTienGiam))
            .ToListAsync(ct);
    }

    private static (DateTime From, DateTime To, string Preset) ResolveRange(string? preset, DateTime? tuNgay, DateTime? denNgay)
    {
        var today = DateTime.Today;
        if (string.IsNullOrEmpty(preset) && (tuNgay != null || denNgay != null))
        {
            var f = (tuNgay ?? today.AddDays(-29)).Date;
            var t = (denNgay ?? today).Date;
            if (t < f) t = f;
            // Giới hạn tối đa 366 ngày cho một lần thống kê.
            if ((t - f).TotalDays > 366) f = t.AddDays(-365);
            return (f, t, "custom");
        }

        return (preset ?? "30d") switch
        {
            "today" => (today, today, "today"),
            "7d" => (today.AddDays(-6), today, "7d"),
            "month" => (new DateTime(today.Year, today.Month, 1), today, "month"),
            _ => (today.AddDays(-29), today, "30d"),
        };
    }
}
