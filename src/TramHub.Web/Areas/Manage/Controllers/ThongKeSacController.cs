using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;

namespace TramHub.Web.Areas.Manage.Controllers;

/// <summary>
/// Dashboard phân tích chuyên sâu hoạt động sạc điện: xu hướng theo ngày/tuần,
/// giờ cao điểm/thấp điểm 24h, ngày đông/thấp trong tuần, bản đồ nhiệt 7×24,
/// hiệu suất theo model trụ sạc, phân tích lợi nhuận theo biểu giá EVN 3 khung giờ
/// và đề xuất chương trình khuyến mãi theo thời điểm.
/// </summary>
[Area("Manage"), Authorize(Policy = Policies.NhanVienTram), RequireModule(SourceModule.Loyalty)]
public class ThongKeSacController : Controller
{
    private readonly AppDbContext _db;
    private readonly StationScope _scope;
    private readonly AuditWriter _audit;

    public ThongKeSacController(AppDbContext db, StationScope scope, AuditWriter audit)
    {
        _db = db;
        _scope = scope;
        _audit = audit;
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
        if (stationId != null && stations.All(s => s.Id != stationId))
            stationId = null;

        var totalDays = (int)(to - from).TotalDays + 1;
        var prevTo = from.AddDays(-1);
        var prevFrom = prevTo.AddDays(-(totalDays - 1));

        var currentRows = await LoadRowsAsync(from, to, stationId, ct);
        var previousRows = await LoadRowsAsync(prevFrom, prevTo, stationId, ct);
        var schedules = await GetSchedulesAsync(ct);

        var rulesQuery = _db.PointRateRules.AsNoTracking().Where(r => r.DangBat);
        if (stationId != null)
            rulesQuery = rulesQuery.Where(r => r.StationId == null || r.StationId == stationId);
        var activeRules = await rulesQuery.ToListAsync(ct);

        var report = ChargingStats.Build(currentRows, from, to, schedules, previousRows, activeRules);
        var latestSetting = schedules.Count > 0 ? schedules[^1] : ChargingProfitSetting.Default();

        var vm = new ChargingStatsViewModel
        {
            Preset = resolvedPreset,
            TuNgay = from,
            DenNgay = to,
            StationId = stationId,
            Stations = stations,
            Report = report,
            CauHinhForm = ChargingProfitSettingFormViewModel.FromEntity(latestSetting, resolvedPreset, from, to, stationId),
            LichSuCauHinh = schedules.OrderByDescending(s => s.ApDungTuNgay).ToList(),
            SoKhungGioDiemDangBat = activeRules.Count,
        };
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> LuuCauHinhLoiNhuan(IFormCollection form, CancellationToken ct = default)
    {
        var preset = form["Preset"].ToString();
        var filterTuNgay = ParseDate(form["TuNgay"]);
        var filterDenNgay = ParseDate(form["DenNgay"]);
        int? filterStationId = int.TryParse(form["StationId"], out var sid) ? sid : null;

        IActionResult Fail(string msg)
        {
            TempData["Error"] = msg;
            TempData["OpenProfitConfig"] = "1";
            return RedirectToIndex(preset, filterTuNgay, filterDenNgay, filterStationId);
        }

        int? editId = int.TryParse(form["Id"], out var parsedId) && parsedId > 0 ? parsedId : null;

        var effectiveDate = ParseDate(form["ApDungTuNgay"]);
        if (effectiveDate == null)
            return Fail("Ngày áp dụng không hợp lệ. Vui lòng chọn lại ngày áp dụng.");

        var cheDoRaw = int.TryParse(form["CheDoTinh"], out var mInt) ? mInt : (int)ChargingProfitMode.NhuongQuyenVin;
        var cheDo = Enum.IsDefined(typeof(ChargingProfitMode), cheDoRaw)
            ? (ChargingProfitMode)cheDoRaw
            : ChargingProfitMode.NhuongQuyenVin;

        if (!TryParseDecimal(form["NguongCongSuatTruLonKw"], 120m, out var nguongKw) || nguongKw < 1m || nguongKw > 1000m)
            return Fail("Ngưỡng công suất trụ lớn phải từ 1 đến 1.000 kW.");
        if (!TryParseDecimal(form["TienChiaSeTruLon"], 850m, out var tienTruLon) || tienTruLon < 0m || tienTruLon > 100_000m)
            return Fail("Mức chia sẻ trụ lớn phải từ 0 đến 100.000 đ/kWh.");
        if (!TryParseDecimal(form["TienChiaSeTruNho"], 750m, out var tienTruNho) || tienTruNho < 0m || tienTruNho > 100_000m)
            return Fail("Mức chia sẻ trụ nhỏ phải từ 0 đến 100.000 đ/kWh.");
        if (!TryParseDecimal(form["DonGiaBanMacDinh"], 3858m, out var donGiaBan) || donGiaBan < 0m || donGiaBan > 100_000m)
            return Fail("Đơn giá bán mặc định phải từ 0 đến 100.000 đ/kWh.");
        if (!TryParseDecimal(form["TyLeChiaSeDoanhThu"], 100m, out var tyLeChiaSe) || tyLeChiaSe < 0m || tyLeChiaSe > 100m)
            return Fail("Tỷ lệ doanh thu chủ trạm hưởng phải từ 0% đến 100%.");

        if (!TryParseDecimal(form["GiaDienCaoDiem"], 4587m, out var giaCaoDiem) || giaCaoDiem < 0m || giaCaoDiem > 100_000m)
            return Fail("Giá điện cao điểm EVN phải từ 0 đến 100.000 đ/kWh.");
        if (!TryParseDecimal(form["GiaDienBinhThuong"], 2666m, out var giaBinhThuong) || giaBinhThuong < 0m || giaBinhThuong > 100_000m)
            return Fail("Giá điện bình thường EVN phải từ 0 đến 100.000 đ/kWh.");
        if (!TryParseDecimal(form["GiaDienThapDiem"], 1622m, out var giaThapDiem) || giaThapDiem < 0m || giaThapDiem > 100_000m)
            return Fail("Giá điện thấp điểm EVN phải từ 0 đến 100.000 đ/kWh.");

        var coDienMatTroi = form["CoDienMatTroi"].Any(v => string.Equals(v, "true", StringComparison.OrdinalIgnoreCase));
        var matTroiTuGio = ParseTime(form["MatTroiTuGio"], new TimeSpan(8, 30, 0));
        var matTroiDenGio = ParseTime(form["MatTroiDenGio"], new TimeSpan(16, 0, 0));
        if (!TryParseDecimal(form["TyLeDienMatTroiPhanTram"], 70m, out var tyLeDmt) || tyLeDmt < 0m || tyLeDmt > 100m)
            return Fail("Tỷ lệ tải cấp từ điện mặt trời phải từ 0% đến 100%.");
        if (!TryParseDecimal(form["GiaDienMatTroi"], 0m, out var giaDmt) || giaDmt < 0m || giaDmt > 100_000m)
            return Fail("Giá vốn / khấu hao điện mặt trời phải từ 0 đến 100.000 đ/kWh.");

        if (!TryParseDecimal(form["ChiPhiKhacMoiKwh"], 0m, out var chiPhiKhac) || chiPhiKhac < 0m || chiPhiKhac > 100_000m)
            return Fail("Chi phí biến đổi khác phải từ 0 đến 100.000 đ/kWh.");
        if (!TryParseDecimal(form["ChiPhiCoDinhThang"], 0m, out var chiPhiCoDinh) || chiPhiCoDinh < 0m || chiPhiCoDinh > 10_000_000_000m)
            return Fail("Chi phí cố định hàng tháng không hợp lệ.");

        var ghiChuRaw = form["GhiChu"].ToString().Trim();
        if (ghiChuRaw.Length > 200)
            ghiChuRaw = ghiChuRaw[..200];

        var dateOnly = effectiveDate.Value.Date;
        var duplicateExists = await _db.ChargingProfitSettings
            .AnyAsync(x => x.ApDungTuNgay == dateOnly && (editId == null || x.Id != editId.Value), ct);
        if (duplicateExists)
            return Fail($"Đã có mốc cấu hình áp dụng từ ngày {dateOnly:dd/MM/yyyy}. Hãy bấm Sửa mốc đó hoặc chọn ngày hiệu lực khác.");

        ChargingProfitSetting setting;
        bool isNew;
        if (editId is int id)
        {
            var existing = await _db.ChargingProfitSettings.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (existing == null)
                return Fail("Không tìm thấy mốc cấu hình cần sửa.");
            setting = existing;
            isNew = false;
        }
        else
        {
            setting = new ChargingProfitSetting();
            _db.ChargingProfitSettings.Add(setting);
            isNew = true;
        }

        setting.ApDungTuNgay = dateOnly;
        setting.GhiChu = string.IsNullOrEmpty(ghiChuRaw) ? null : ghiChuRaw;
        setting.CheDoTinh = cheDo;
        setting.NguongCongSuatTruLonKw = Math.Round(nguongKw, 2);
        setting.TienChiaSeTruLon = Math.Round(tienTruLon, 0);
        setting.TienChiaSeTruNho = Math.Round(tienTruNho, 0);
        setting.TienChiaSeMoiKwh = Math.Round(tienTruNho, 0);
        setting.DonGiaBanMacDinh = Math.Round(donGiaBan, 0);
        setting.TyLeChiaSeDoanhThu = Math.Round(tyLeChiaSe, 2);
        setting.GiaDienThapDiem = Math.Round(giaThapDiem, 0);
        setting.GiaDienBinhThuong = Math.Round(giaBinhThuong, 0);
        setting.GiaDienCaoDiem = Math.Round(giaCaoDiem, 0);
        setting.CoDienMatTroi = coDienMatTroi;
        setting.MatTroiTuGio = matTroiTuGio;
        setting.MatTroiDenGio = matTroiDenGio;
        setting.TyLeDienMatTroiPhanTram = Math.Round(tyLeDmt, 2);
        setting.GiaDienMatTroi = Math.Round(giaDmt, 0);
        setting.ChiPhiKhacMoiKwh = Math.Round(chiPhiKhac, 0);
        setting.ChiPhiCoDinhThang = Math.Round(chiPhiCoDinh, 0);
        setting.CapNhatLuc = DateTime.Now;

        var modeDesc = setting.CheDoTinh == ChargingProfitMode.NhuongQuyenVin
            ? $"Từ {dateOnly:dd/MM/yyyy} · Nhượng quyền Vin (≥{setting.NguongCongSuatTruLonKw:0.#}kW: {setting.TienChiaSeTruLon:N0}đ, nhỏ hơn: {setting.TienChiaSeTruNho:N0}đ)" +
              (setting.CoDienMatTroi ? $" + ĐMT {setting.MatTroiTuGio:hh\\:mm}–{setting.MatTroiDenGio:hh\\:mm} ({setting.TyLeDienMatTroiPhanTram:0.#}%)" : "")
            : $"Từ {dateOnly:dd/MM/yyyy} · Tự doanh EVN ({setting.GiaDienThapDiem:N0}/{setting.GiaDienBinhThuong:N0}/{setting.GiaDienCaoDiem:N0})";
        _audit.Add(isNew ? "Thêm mốc chia sẻ lợi nhuận sạc" : "Cập nhật mốc chia sẻ lợi nhuận sạc", modeDesc);
        await _db.SaveChangesAsync(ct);

        TempData["Success"] = isNew
            ? $"Đã thêm mốc chia sẻ áp dụng từ ngày {dateOnly:dd/MM/yyyy}. Các phiên trước ngày này vẫn giữ nguyên mức cũ."
            : $"Đã cập nhật mốc chia sẻ áp dụng từ ngày {dateOnly:dd/MM/yyyy}.";
        return RedirectToIndex(preset, filterTuNgay, filterDenNgay, filterStationId);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> XoaMocCauHinh(
        int id,
        string? preset = null,
        DateTime? tuNgay = null,
        DateTime? denNgay = null,
        int? stationId = null,
        CancellationToken ct = default)
    {
        var setting = await _db.ChargingProfitSettings.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (setting == null)
        {
            TempData["Error"] = "Không tìm thấy mốc cấu hình cần xóa.";
            return RedirectToIndex(preset, tuNgay, denNgay, stationId);
        }

        var dateLabel = setting.ApDungTuNgay.ToString("dd/MM/yyyy");
        _db.ChargingProfitSettings.Remove(setting);
        _audit.Add("Xóa mốc chia sẻ lợi nhuận sạc", $"Mốc từ {dateLabel}" + (setting.GhiChu != null ? $" ({setting.GhiChu})" : ""));
        await _db.SaveChangesAsync(ct);

        TempData["Success"] = $"Đã xóa mốc cấu hình áp dụng từ ngày {dateLabel}.";
        return RedirectToIndex(preset, tuNgay, denNgay, stationId);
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
        if (stationId != null && stations.All(s => s.Id != stationId))
            stationId = null;

        var stationName = stationId != null ? stations.FirstOrDefault(s => s.Id == stationId)?.TenTram : null;
        var totalDays = (int)(to - from).TotalDays + 1;
        var prevTo = from.AddDays(-1);
        var prevFrom = prevTo.AddDays(-(totalDays - 1));

        var currentRows = await LoadRowsAsync(from, to, stationId, ct);
        var previousRows = await LoadRowsAsync(prevFrom, prevTo, stationId, ct);
        var schedules = await GetSchedulesAsync(ct);
        var activeRules = await _db.PointRateRules.AsNoTracking().Where(r => r.DangBat).ToListAsync(ct);

        var report = ChargingStats.Build(currentRows, from, to, schedules, previousRows, activeRules);
        var bytes = ChargingStats.ExportExcel(report, stationName);
        var fileName = $"thong-ke-sac-{from:yyyyMMdd}-{to:yyyyMMdd}.xlsx";
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
    }

    private async Task<List<ChargingProfitSetting>> GetSchedulesAsync(CancellationToken ct) =>
        await _db.ChargingProfitSettings.AsNoTracking()
            .OrderBy(s => s.ApDungTuNgay)
            .ThenBy(s => s.Id)
            .ToListAsync(ct);

    private async Task<List<ChargingStatRow>> LoadRowsAsync(DateTime from, DateTime to, int? stationId, CancellationToken ct)
    {
        var allowed = await _scope.AllowedStationIdsAsync();
        var toExclusive = to.Date.AddDays(1);

        var q = _db.ChargingSessions.AsNoTracking()
            .Where(s => s.BatDau >= from.Date && s.BatDau < toExclusive);

        if (allowed != null) q = q.Where(s => allowed.Contains(s.StationId));
        if (stationId != null) q = q.Where(s => s.StationId == stationId);

        return await q.Select(s => new ChargingStatRow(
                s.Id,
                s.StationId,
                s.Station != null ? s.Station.TenTram : "?",
                s.Station != null ? s.Station.DonGiaKwh : null,
                s.Station != null ? s.Station.SoCongSac : null,
                s.Model,
                s.BatDau,
                s.Dung,
                s.KetThuc,
                s.Kwh,
                s.TongTien))
            .ToListAsync(ct);
    }

    private IActionResult RedirectToIndex(string? preset, DateTime? tuNgay, DateTime? denNgay, int? stationId) =>
        RedirectToAction(nameof(Index), new
        {
            preset = preset == "custom" ? null : preset,
            tuNgay = preset == "custom" ? tuNgay?.ToString("yyyy-MM-dd") : null,
            denNgay = preset == "custom" ? denNgay?.ToString("yyyy-MM-dd") : null,
            stationId,
        });

    private static (DateTime From, DateTime To, string Preset) ResolveRange(string? preset, DateTime? tuNgay, DateTime? denNgay)
    {
        var today = DateTime.Today;
        if (string.IsNullOrEmpty(preset) && (tuNgay != null || denNgay != null))
        {
            var f = (tuNgay ?? today.AddDays(-29)).Date;
            var t = (denNgay ?? today).Date;
            if (t < f) t = f;
            if ((t - f).TotalDays > 366) f = t.AddDays(-365);
            return (f, t, "custom");
        }

        var firstOfMonth = new DateTime(today.Year, today.Month, 1);
        var prevMonthStart = firstOfMonth.AddMonths(-1);
        var prevMonthEnd = firstOfMonth.AddDays(-1);

        return (preset ?? "30d") switch
        {
            "7d" => (today.AddDays(-6), today, "7d"),
            "90d" => (today.AddDays(-89), today, "90d"),
            "month" => (firstOfMonth, today, "month"),
            "prev-month" => (prevMonthStart, prevMonthEnd, "prev-month"),
            _ => (today.AddDays(-29), today, "30d"),
        };
    }

    /// <summary>Đọc số thập phân không phụ thuộc culture (nhận cả dấu chấm từ input type="number" lẫn dấu phẩy tiếng Việt).</summary>
    private static bool TryParseDecimal(string? raw, decimal defaultWhenEmpty, out decimal value)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            value = defaultWhenEmpty;
            return true;
        }

        var s = raw.Trim().Replace(" ", "").Replace("đ", "").Replace("₫", "").Replace("%", "");
        if (s.Length == 0)
        {
            value = defaultWhenEmpty;
            return true;
        }

        var hasDot = s.Contains('.');
        var hasComma = s.Contains(',');
        if (hasComma && !hasDot)
        {
            s = Regex.IsMatch(s, @"^\d{1,3}(,\d{3}){2,}$") ? s.Replace(",", "") : s.Replace(',', '.');
        }
        else if (hasDot && !hasComma)
        {
            if (Regex.IsMatch(s, @"^\d{1,3}(\.\d{3}){2,}$"))
                s = s.Replace(".", "");
        }
        else if (hasDot && hasComma)
        {
            if (s.LastIndexOf(',') > s.LastIndexOf('.'))
                s = s.Replace(".", "").Replace(',', '.');
            else
                s = s.Replace(",", "");
        }

        return decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
    }

    private static DateTime? ParseDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = raw.Trim();
        string[] formats = ["yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy"];
        if (DateTime.TryParseExact(s, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            return dt.Date;
        return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt) ? dt.Date : null;
    }

    private static TimeSpan ParseTime(string? raw, TimeSpan fallback)
    {
        if (string.IsNullOrWhiteSpace(raw)) return fallback;
        return TimeSpan.TryParse(raw.Trim(), CultureInfo.InvariantCulture, out var ts) ? ts : fallback;
    }
}
