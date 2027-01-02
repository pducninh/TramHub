using TramHub.Core.Channels.Zalo;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Core.Shared;
using TramHub.Core.Loyalty;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Loyalty;
using TramHub.Infrastructure.Shared;
using TramHub.Infrastructure.Shared.Fleet;
using TramHub.Infrastructure.Shared.Wallet;
using TramHub.Web.Controllers;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Shared.Wallet;

namespace TramHub.Web.Areas.Manage.Controllers;

/// <summary>Phiếu tích điểm khách gửi: xem ảnh, duyệt (theo số kWh trong Excel) hoặc từ chối.</summary>
[Area("Manage"), Authorize(Policy = Policies.NhanVienTram), RequireModule(SourceModule.Loyalty)]
public class PhieuTichDiemController : Controller
{
    private readonly AppDbContext _db;
    private readonly StationScope _scope;
    private readonly AuditWriter _audit;
    private readonly ITenantContext _tenant;
    private readonly StorageOptions _storage;

    public PhieuTichDiemController(AppDbContext db, StationScope scope, AuditWriter audit, ITenantContext tenant, StorageOptions storage)
    {
        _db = db;
        _scope = scope;
        _audit = audit;
        _tenant = tenant;
        _storage = storage;
    }

    public async Task<IActionResult> Index([FromQuery] ClaimFilter loc)
    {
        if (loc.Trang < 1) loc.Trang = 1;
        var trams = await _scope.StationsAsync();
        var ids = trams.Select(t => t.Id).ToList();

        var scoped = _db.PointClaims.AsNoTracking().Where(c => ids.Contains(c.StationId));
        if (loc.TramId is int tid) scoped = scoped.Where(c => c.StationId == tid);

        var vm = new ClaimListViewModel
        {
            Loc = loc,
            Trams = trams,
            DemTheoTrangThai = await scoped.GroupBy(c => c.TrangThai).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N),
        };

        var q = scoped;
        if (loc.TrangThai is ClaimStatus st) q = q.Where(c => c.TrangThai == st);
        if (!string.IsNullOrWhiteSpace(loc.Tim))
        {
            var k = loc.Tim.Trim().ToLower();
            q = q.Where(c => c.MaPhien.StartsWith(k) || c.Customer!.SoDienThoai.Contains(k));
        }
        vm.TongSo = await q.CountAsync();
        vm.SoTrang = Math.Max(1, (int)Math.Ceiling(vm.TongSo / (double)ClaimListViewModel.PageSize));
        if (loc.Trang > vm.SoTrang) loc.Trang = vm.SoTrang;
        vm.Items = await q.Include(c => c.Customer).Include(c => c.Station)
            .OrderByDescending(c => c.NgayGui)
            .Skip((loc.Trang - 1) * ClaimListViewModel.PageSize).Take(ClaimListViewModel.PageSize)
            .ToListAsync();
        return View(vm);
    }

    public async Task<IActionResult> ChiTiet(long id)
    {
        var c = await LoadAsync(id, track: false);
        if (c == null) return NotFound();
        var session = await FindSessionAsync(c);
        var rateRules = session == null ? null : await _db.PointRateRules.AsNoTracking().Where(r => r.DangBat).ToListAsync();
        ImportBatch? importBatch = session == null
            ? null
            : await _db.ImportBatches.AsNoTracking()
                .FirstOrDefaultAsync(b => b.Id == session.ImportBatchId && b.TenantId == c.TenantId);

        var allowedStationIds = await _scope.AllowedStationIdsAsync();
        var previousClaimsQuery = _db.PointClaims.AsNoTracking()
            .Where(p => p.TenantId == c.TenantId && p.CustomerId == c.CustomerId && p.Id != c.Id);
        if (allowedStationIds != null)
            previousClaimsQuery = previousClaimsQuery.Where(p => allowedStationIds.Contains(p.StationId));
        var previousClaims = await previousClaimsQuery
            .Select(p => new { p.TrangThai, p.DiemCong })
            .ToListAsync();

        var excelIssues = session == null
            ? new List<string>
            {
                c.TrangThai == ClaimStatus.KhongTimThay
                    ? "Đã đối soát nhưng chưa tìm thấy mã phiên trong dữ liệu Excel của trạm."
                    : "Chưa có phiên này trong dữ liệu Excel; chưa thể kết luận phiếu sai. Hãy nhập file mới nhất sau khi dữ liệu ngày sạc được cập nhật."
            }
            : ClaimRules.CompareWithSession(
                c.AnhKwh,
                c.AnhBatDau,
                new SessionFacts(session.Id, session.BatDau, session.Kwh, session.KetThuc, session.ThieuKwh));
        var excelCanXemLai = session == null || excelIssues.Count > 0;
        if (session != null && excelIssues.Count == 0)
            excelIssues.Add("Số kWh và giờ bắt đầu trên phiếu khớp với dữ liệu Excel.");

        return View(new ClaimDetailViewModel
        {
            Claim = c,
            Session = session,
            ImportBatch = importBatch,
            CoTheDuyet = session != null && !session.ThieuKwh && IsOpen(c.TrangThai),
            DiemNeuDuyet = session == null || session.ThieuKwh ? null : PointRules.Calculate(session.Kwh, session.BatDau, session.KetThuc, rateRules, session.StationId,
                await FleetLookup.MultiplierAsync(_db, c.TenantId, c.Customer?.SoDienThoai), session.Model),
            SoPhieuTruoc = previousClaims.Count,
            SoPhienDaTichDiemTruoc = previousClaims.Count(p => p.TrangThai == ClaimStatus.DaXacNhan),
            DiemDaCongTruoc = previousClaims.Where(p => p.TrangThai == ClaimStatus.DaXacNhan).Sum(p => p.DiemCong ?? 0),
            DiemKhaDung = await WalletLedger.AvailableAsync(_db, c.CustomerId, c.TenantId),
            KetQuaDoiSoatExcel = excelIssues,
            ExcelCanXemLai = excelCanXemLai,
        });
    }

    public async Task<IActionResult> Anh(long id)
    {
        var c = await LoadAsync(id, track: false);
        return ReceiptFile.Serve(this, _storage, c?.AnhPath);
    }

    /// <summary>Duyệt: bắt buộc có phiên trong Excel; điểm = số kWh trong Excel (làm tròn xuống).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Duyet(long id)
    {
        var c = await LoadAsync(id, track: true);
        if (c == null) return NotFound();
        if (!IsOpen(c.TrangThai))
        {
            TempData["Error"] = "Phiếu đã được xử lý trước đó.";
            return RedirectToAction(nameof(ChiTiet), new { id });
        }
        var session = await FindSessionAsync(c);
        if (session == null)
        {
            TempData["Error"] = "Chưa có phiên này trong dữ liệu Excel của trạm. Vui lòng nhập file Excel mới nhất rồi duyệt.";
            return RedirectToAction(nameof(ChiTiet), new { id });
        }
        if (session.ThieuKwh)
        {
            TempData["Error"] = "Phiên đã có trong Excel nhưng thiếu kWh nên chưa thể cộng điểm. Chỉ duyệt sau khi có số kWh xác thực.";
            return RedirectToAction(nameof(ChiTiet), new { id });
        }
        var rateRules = await _db.PointRateRules.AsNoTracking().Where(r => r.DangBat).ToListAsync();
        var heSo = await FleetLookup.MultiplierAsync(_db, c.TenantId, c.Customer?.SoDienThoai);
        var points = PointRules.Calculate(session.Kwh, session.BatDau, session.KetThuc, rateRules, session.StationId, heSo, session.Model);
        c.SessionId = session.Id;
        c.HeSoDiem = heSo;
        c.TrangThai = ClaimStatus.DaXacNhan;
        c.DiemCong = points;
        c.NgayXuLy = DateTime.Now;
        c.NguoiXuLyId = _tenant.UserId;
        c.NguoiXuLyTen = _tenant.UserName;
        ClaimCredit.Add(_db, c, points, _tenant.UserId, _tenant.UserName);
        ZaloNotify.Customer(_db, c.TenantId, c.CustomerId, ZaloKinds.CongDiem, ZaloText.Credited(points, c.MaPhien, c.Station?.TenTram ?? "trạm", ZaloText.Account(c.Customer?.SoDienThoai, c.Customer?.HoTen, daXacMinh: true)));
        _audit.Add("Duyệt phiếu tích điểm", $"{c.MaPhien}: +{points} điểm cho {c.Customer?.SoDienThoai}");
        await _db.SaveChangesAsync();
        TempData["Success"] = $"Đã cộng {points:N0} điểm cho khách.";
        return RedirectToAction(nameof(Index), new { TrangThai = ClaimStatus.CanXemLai });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TuChoi(long id, string? lyDo)
    {
        var c = await LoadAsync(id, track: true);
        if (c == null) return NotFound();
        if (string.IsNullOrWhiteSpace(lyDo))
        {
            TempData["Error"] = "Vui lòng ghi lý do từ chối (khách sẽ thấy lý do này).";
            return RedirectToAction(nameof(ChiTiet), new { id });
        }
        if (!IsOpen(c.TrangThai))
        {
            TempData["Error"] = "Phiếu đã được xử lý trước đó.";
            return RedirectToAction(nameof(ChiTiet), new { id });
        }
        c.TrangThai = ClaimStatus.TuChoi;
        c.GhiChu = "Từ chối: " + lyDo.Trim();
        c.DiemCong = null;
        c.NgayXuLy = DateTime.Now;
        c.NguoiXuLyId = _tenant.UserId;
        c.NguoiXuLyTen = _tenant.UserName;
        ZaloNotify.Customer(_db, c.TenantId, c.CustomerId, ZaloKinds.TuChoi, ZaloText.Rejected(c.MaPhien, c.Station?.TenTram ?? "trạm", lyDo.Trim(), ZaloText.Account(c.Customer?.SoDienThoai, c.Customer?.HoTen, daXacMinh: true)));
        _audit.Add("Từ chối phiếu tích điểm", $"{c.MaPhien}: {lyDo.Trim()}");
        await _db.SaveChangesAsync();
        TempData["Success"] = "Đã từ chối phiếu.";
        return RedirectToAction(nameof(Index), new { TrangThai = ClaimStatus.CanXemLai });
    }

    /// <summary>Chạy lại đối soát toàn bộ phiếu đang chờ với dữ liệu Excel đã nhập.</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> DoiSoat()
    {
        var s = await ClaimReconciler.ReconcileAsync(_db, _tenant.TenantId!.Value);
        TempData["Success"] = $"Đối soát xong: {s.XacNhan} phiếu được cộng điểm ({s.DiemCong:N0} điểm), {s.CanXemLai} phiếu cần xem lại, {s.KhongTimThay} phiếu không tìm thấy phiên."
            + (s.ChuyenTram > 0 ? $" Đã tự chuyển {s.ChuyenTram} phiếu về đúng trạm theo Excel." : "");
        return RedirectToAction(nameof(Index));
    }

    private static bool IsOpen(ClaimStatus s) => s is ClaimStatus.ChoDoiSoat or ClaimStatus.CanXemLai or ClaimStatus.KhongTimThay;

    /// <summary>Nhân viên ghi / sửa biển số xe của lượt sạc (để thống kê theo xe, doanh nghiệp). Không đổi điểm.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SuaBienSo(long id, string? bienSo)
    {
        var c = await LoadAsync(id, track: true);
        if (c == null) return NotFound();
        string? plate = null;
        if (!string.IsNullOrWhiteSpace(bienSo))
        {
            plate = TramHub.Core.Shared.Fleet.VehiclePlate.Normalize(bienSo);
            if (plate == null)
            {
                TempData["Error"] = "Biển số chưa đúng định dạng (VD 51K-123.45).";
                return RedirectToAction(nameof(ChiTiet), new { id });
            }
        }
        var old = c.BienSo;
        c.BienSo = plate;
        _audit.Add("Sửa biển số phiếu tích điểm",
            $"{c.MaPhien}: {(string.IsNullOrEmpty(old) ? "(trống)" : TramHub.Core.Shared.Fleet.VehiclePlate.Format(old))} → {(plate == null ? "(trống)" : TramHub.Core.Shared.Fleet.VehiclePlate.Format(plate))}");
        await _db.SaveChangesAsync();
        TempData["Success"] = plate == null ? "Đã xóa biển số của phiếu." : $"Đã ghi biển số {TramHub.Core.Shared.Fleet.VehiclePlate.Format(plate)}.";
        return RedirectToAction(nameof(ChiTiet), new { id });
    }

    private async Task<PointClaim?> LoadAsync(long id, bool track)
    {
        var allowed = await _scope.AllowedStationIdsAsync();
        var q = _db.PointClaims.Include(c => c.Customer).Include(c => c.Station).Where(c => c.Id == id);
        if (!track) q = q.AsNoTracking();
        var c = await q.FirstOrDefaultAsync();
        return c != null && (allowed == null || allowed.Contains(c.StationId)) ? c : null;
    }

    private Task<ChargingSession?> FindSessionAsync(PointClaim c) =>
        c.SessionId is long sid
            ? _db.ChargingSessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sid)
            : _db.ChargingSessions.AsNoTracking().FirstOrDefaultAsync(s => s.MaPhien == c.MaPhien && s.StationId == c.StationId);
}
