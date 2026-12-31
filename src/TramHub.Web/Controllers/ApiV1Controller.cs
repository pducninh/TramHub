using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Loyalty;
using TramHub.Core.Pos;
using TramHub.Core.Shared.Text;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Controllers;

/// <summary>
/// API mở (chỉ đọc) cho chủ đầu tư gói Chuỗi: trạm, phiên sạc, khách & điểm, đơn bán hàng.
/// AppDbContext tự lọc theo chủ đầu tư của khóa API (claim). Ngày dạng yyyy-MM-dd; tối đa 92 ngày / lần; phân trang 500 dòng.
/// </summary>
[ApiController, Route("api/v1"), Authorize(Policy = ApiKeyAuthHandler.Policy), EnableRateLimiting(ApiKeyAuthHandler.RateLimit)]
public class ApiV1Controller : ControllerBase
{
    public const int PageSize = 500;
    public const int MaxDays = 92;
    private readonly AppDbContext _db;

    public ApiV1Controller(AppDbContext db) => _db = db;

    private static bool TryRange(string? tu, string? den, out DateTime from, out DateTime to, out string? error)
    {
        error = null;
        to = DateTime.TryParseExact(den, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.AddDays(1) : DateTime.Today.AddDays(1);
        from = DateTime.TryParseExact(tu, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f : to.AddDays(-7);
        if (from >= to) error = "Ngày bắt đầu (tu) phải trước ngày kết thúc (den).";
        else if ((to - from).TotalDays > MaxDays) error = $"Mỗi lần lấy tối đa {MaxDays} ngày.";
        return error == null;
    }

    private BadRequestObjectResult Bad(string error) => BadRequest(new { ok = false, error });

    /// <summary>GET /api/v1/tram — danh sách trạm.</summary>
    [HttpGet("tram")]
    public async Task<IActionResult> Tram(CancellationToken ct) => Ok(new
    {
        ok = true,
        duLieu = await _db.Stations.AsNoTracking().OrderBy(s => s.MaTram)
            .Select(s => new { id = s.Id, maTram = s.MaTram, tenTram = s.TenTram, diaChi = s.DiaChi, tinhThanh = s.TinhThanh, dangHoatDong = s.DangHoatDong })
            .ToListAsync(ct),
    });

    /// <summary>GET /api/v1/phien-sac?tu=&amp;den=&amp;tram=&amp;trang= — phiên sạc theo NGÀY KẾT THÚC (như thống kê).</summary>
    [HttpGet("phien-sac")]
    public async Task<IActionResult> PhienSac(string? tu, string? den, int? tram, int trang = 1, CancellationToken ct = default)
    {
        if (!TryRange(tu, den, out var from, out var to, out var err)) return Bad(err!);
        var q = _db.ChargingSessions.AsNoTracking().Where(s => s.BatDau >= from - SessionDay.LuiLocBatDau && s.BatDau < to);
        if (tram != null) q = q.Where(s => s.StationId == tram);
        var rows = (await q.OrderBy(s => s.BatDau).ThenBy(s => s.Id)
                .Select(s => new { s.Id, s.MaPhien, s.StationId, s.BatDau, s.Dung, s.KetThuc, s.Kwh, s.TongTien, s.TienPhatQuaGio, s.Model })
                .ToListAsync(ct))
            .Where(s => SessionDay.MocGhiNhan(s.BatDau, s.Dung, s.KetThuc) is var m && m >= from && m < to)
            .ToList();
        var page = Math.Max(1, trang);
        return Ok(new
        {
            ok = true,
            trang = page,
            tongSo = rows.Count,
            coTrangSau = rows.Count > page * PageSize,
            duLieu = rows.Skip((page - 1) * PageSize).Take(PageSize).Select(s => new
            {
                maPhien = s.MaPhien, tramId = s.StationId, batDau = s.BatDau, ketThuc = s.KetThuc ?? s.Dung, kwh = s.Kwh,
                tongTien = s.TongTien, tienPhatQuaGio = s.TienPhatQuaGio, model = s.Model,
            }),
        });
    }

    /// <summary>GET /api/v1/khach?trang= — khách có điểm ở chủ đầu tư (số dư = tổng sổ cái).</summary>
    [HttpGet("khach")]
    public async Task<IActionResult> Khach(int trang = 1, CancellationToken ct = default)
    {
        var page = Math.Max(1, trang);
        var wallets = _db.PointLedgers.AsNoTracking().GroupBy(l => l.CustomerId)
            .Select(g => new { CustomerId = g.Key, SoDu = g.Sum(l => l.SoDiem), LanCuoi = g.Max(l => l.ThoiGian) });
        var total = await wallets.CountAsync(ct);
        var list = await wallets.OrderBy(w => w.CustomerId).Skip((page - 1) * PageSize).Take(PageSize)
            .Join(_db.Customers.AsNoTracking(), w => w.CustomerId, c => c.Id,
                (w, c) => new { khachId = c.Id, soDienThoai = c.SoDienThoai, hoTen = c.HoTen, soDu = w.SoDu, lanGiaoDichCuoi = w.LanCuoi })
            .ToListAsync(ct);
        return Ok(new { ok = true, trang = page, tongSo = total, coTrangSau = total > page * PageSize, duLieu = list });
    }

    /// <summary>GET /api/v1/khach/{soDienThoai} — tra điểm một khách.</summary>
    [HttpGet("khach/{soDienThoai}")]
    public async Task<IActionResult> KhachTheoSdt(string soDienThoai, CancellationToken ct)
    {
        var phone = TextNormalizer.Phone(soDienThoai);
        if (phone == null) return Bad("Số điện thoại không hợp lệ.");
        var c = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.SoDienThoai == phone, ct);
        var ledgers = c == null ? null : await _db.PointLedgers.AsNoTracking().Where(l => l.CustomerId == c.Id).ToListAsync(ct);
        if (c == null || ledgers!.Count == 0) return NotFound(new { ok = false, error = "Khách chưa có điểm ở chủ đầu tư này." });
        return Ok(new
        {
            ok = true,
            duLieu = new
            {
                khachId = c.Id, soDienThoai = c.SoDienThoai, hoTen = c.HoTen, soDu = ledgers.Sum(l => l.SoDiem),
                giaoDichGanDay = ledgers.OrderByDescending(l => l.ThoiGian).Take(20)
                    .Select(l => new { thoiGian = l.ThoiGian, soDiem = l.SoDiem, loai = l.Loai.ToString(), nguon = l.SourceModule.ToString(), maThamChieu = l.ReferenceId, ghiChu = l.GhiChu }),
            },
        });
    }

    /// <summary>GET /api/v1/ban-hang?tu=&amp;den=&amp;tram=&amp;trang= — hóa đơn bán hàng đã thu.</summary>
    [HttpGet("ban-hang")]
    public async Task<IActionResult> BanHang(string? tu, string? den, int? tram, int trang = 1, CancellationToken ct = default)
    {
        if (!TryRange(tu, den, out var from, out var to, out var err)) return Bad(err!);
        var q = _db.PosOrders.AsNoTracking().Where(o => o.TrangThai == PosOrderStatus.DaThanhToan && o.ThanhToanLuc >= from && o.ThanhToanLuc < to);
        if (tram != null) q = q.Where(o => o.StationId == tram);
        var page = Math.Max(1, trang);
        var total = await q.CountAsync(ct);
        var list = await q.OrderBy(o => o.ThanhToanLuc).Skip((page - 1) * PageSize).Take(PageSize).Include(o => o.Lines).Include(o => o.Shop).ToListAsync(ct);
        return Ok(new
        {
            ok = true, trang = page, tongSo = total, coTrangSau = total > page * PageSize,
            duLieu = list.Select(o => new
            {
                soHoaDon = o.SoHoaDon, tramId = o.StationId, quanId = o.ShopId, tenQuan = o.Shop?.Ten, quanCuaChuTram = o.Shop == null || o.Shop.LaCuaChuTram, thanhToanLuc = o.ThanhToanLuc, tongTien = o.TongTien, tienMat = o.TienMat,
                chuyenKhoan = o.ChuyenKhoan, soDiemTru = o.SoDiemTru, soDiemCong = o.SoDiemCong, khachId = o.CustomerId, nguon = o.Nguon.ToString(),
                mon = o.Lines.Select(l => new { ten = l.TenMon, tuyChon = l.TuyChon, ghiChu = l.GhiChu, donGia = l.DonGia, soLuong = l.SoLuong }),
            }),
        });
    }
}
