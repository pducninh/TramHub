using TramHub.Core.CarWash;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Core.Loyalty;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Data.Security;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Loyalty;
using TramHub.Infrastructure.Shared;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Infrastructure.Shared.Wallet;

namespace TramHub.Web.Areas.Manage.Controllers;

/// <summary>
/// Khách hàng của chủ đầu tư: chỉ thấy khách đã từng gửi phiếu / có điểm tại chủ đầu tư này.
/// Nhân viên kích hoạt tài khoản tại quầy (QR 10 phút); chủ đầu tư điều chỉnh điểm.
/// </summary>
[Area("Manage"), Authorize(Policy = Policies.NhanVienTram)]
public class KhachHangController : Controller
{
    private readonly AppDbContext _db;
    private readonly AuditWriter _audit;
    private readonly ITenantContext _tenant;
    private readonly SystemDbFactory _dbf;

    public KhachHangController(AppDbContext db, AuditWriter audit, ITenantContext tenant, SystemDbFactory dbf)
    {
        _db = db;
        _audit = audit;
        _tenant = tenant;
        _dbf = dbf;
    }

    /// <summary>Khách còn dùng dịch vụ ở chủ đầu tư khác → không cấp mật khẩu tại quầy (chống chiếm ví chéo chủ đầu tư).</summary>
    private async Task<bool> ResetBlockedAsync(int customerId)
    {
        await using var sys = _dbf.Create();
        return await StaffCustomerReset.UsedByOtherTenantAsync(sys, customerId, _tenant.TenantId!.Value);
    }

    /// <summary>Khách có liên hệ với chủ đầu tư (phiếu sạc, sổ cái điểm, lượt rửa xe) hoặc mở tài khoản tại đây.</summary>
    private IQueryable<Customer> MyCustomers() =>
        _db.Customers.Where(c =>
            c.TaoTaiTenantId == _tenant.TenantId
            || _db.PointClaims.Any(p => p.CustomerId == c.Id)
            || _db.PointLedgers.Any(l => l.CustomerId == c.Id)
            || _db.MoneyLedgers.Any(l => l.CustomerId == c.Id)
            || _db.CarWashSessions.Any(w => w.CustomerId == c.Id));

    public async Task<IActionResult> Index(string? tim, int trang = 1)
    {
        var q = MyCustomers().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(tim))
        {
            var k = tim.Trim();
            var digits = new string(k.Where(char.IsDigit).ToArray());
            q = digits.Length >= 3
                ? q.Where(c => c.SoDienThoai.Contains(digits) || (c.BienSo != null && c.BienSo.Contains(k)))
                : q.Where(c => (c.HoTen != null && c.HoTen.Contains(k)) || (c.BienSo != null && c.BienSo.Contains(k)));
        }
        var vm = new CustomerListViewModel { Tim = tim, TongSo = await q.CountAsync() };
        vm.SoTrang = Math.Max(1, (int)Math.Ceiling(vm.TongSo / (double)CustomerListViewModel.PageSize));
        vm.Trang = Math.Clamp(trang, 1, vm.SoTrang);
        var page = await q.OrderByDescending(c => _db.PointClaims.Where(p => p.CustomerId == c.Id).Max(p => (DateTime?)p.NgayGui))
            .ThenByDescending(c => _db.CarWashSessions.Where(w => w.CustomerId == c.Id).Max(w => (DateTime?)w.TaoLuc))
            .ThenByDescending(c => c.Id)
            .Skip((vm.Trang - 1) * CustomerListViewModel.PageSize).Take(CustomerListViewModel.PageSize)
            .Select(c => new CustomerListItem
            {
                Customer = c,
                SoDu = _db.PointLedgers.Where(l => l.CustomerId == c.Id).Sum(l => (int?)l.SoDiem) ?? 0,
                SoPhieu = _db.PointClaims.Count(p => p.CustomerId == c.Id),
                SoLuotRua = _db.CarWashSessions.Count(w => w.CustomerId == c.Id && w.TrangThai == CarWashSessionStatus.HoanThanh),
                PhieuCuoi = _db.PointClaims.Where(p => p.CustomerId == c.Id).Max(p => (DateTime?)p.NgayGui),
            })
            .ToListAsync();
        vm.Items = page;

        // Top 10 khách hàng sử dụng dịch vụ thường xuyên nhất trong 30 ngày gần nhất (Sạc + Rửa xe)
        if (string.IsNullOrWhiteSpace(tim) && vm.Trang == 1)
        {
            var since30 = DateTime.Today.AddDays(-29);
            var chargeStats = await _db.PointClaims.AsNoTracking()
                .Where(c => c.NgayGui >= since30 && (c.TrangThai == ClaimStatus.DaXacNhan || c.TrangThai == ClaimStatus.ChoDoiSoat))
                .GroupBy(c => c.CustomerId)
                .Select(g => new
                {
                    CustomerId = g.Key,
                    Luot = g.Count(),
                    Kwh = g.Sum(x => x.Session != null ? x.Session.Kwh : (x.AnhKwh ?? 0m)),
                })
                .ToListAsync();

            var washStats = await _db.CarWashSessions.AsNoTracking()
                .Where(w => w.CustomerId != null && w.TaoLuc >= since30
                            && (w.TrangThai == CarWashSessionStatus.HoanThanh || w.TrangThai == CarWashSessionStatus.DangRua)
                            && w.HinhThucThanhToan != CarWashPaymentMethod.BatThu)
                .GroupBy(w => w.CustomerId!.Value)
                .Select(g => new
                {
                    CustomerId = g.Key,
                    Luot = g.Count(),
                    Tien = g.Sum(x => x.SoTien),
                })
                .ToListAsync();

            var chargeMap = chargeStats.ToDictionary(x => x.CustomerId);
            var washMap = washStats.ToDictionary(x => x.CustomerId);
            var activeIds = chargeMap.Keys.Union(washMap.Keys).ToList();

            if (activeIds.Count > 0)
            {
                var rankedIds = activeIds
                    .Select(id => new
                    {
                        Id = id,
                        LuotSac = chargeMap.TryGetValue(id, out var c) ? c.Luot : 0,
                        Kwh = chargeMap.TryGetValue(id, out var c2) ? c2.Kwh : 0m,
                        LuotRua = washMap.TryGetValue(id, out var w) ? w.Luot : 0,
                        TienRua = washMap.TryGetValue(id, out var w2) ? w2.Tien : 0m,
                    })
                    .OrderByDescending(x => x.LuotSac + x.LuotRua)
                    .ThenByDescending(x => x.Kwh)
                    .ThenByDescending(x => x.TienRua)
                    .Take(10)
                    .ToList();

                var topIds = rankedIds.Select(x => x.Id).ToList();
                var custInfo = await _db.Customers.AsNoTracking()
                    .Where(c => topIds.Contains(c.Id))
                    .ToDictionaryAsync(c => c.Id);
                var balances = await _db.PointLedgers.AsNoTracking()
                    .Where(l => topIds.Contains(l.CustomerId))
                    .GroupBy(l => l.CustomerId)
                    .Select(g => new { g.Key, Sum = g.Sum(x => x.SoDiem) })
                    .ToDictionaryAsync(x => x.Key, x => x.Sum);

                vm.Top10Thang = rankedIds
                    .Where(x => custInfo.ContainsKey(x.Id))
                    .Select(x =>
                    {
                        var cu = custInfo[x.Id];
                        return new TopStationCustomerItem(
                            cu.Id, cu.SoDienThoai, cu.HoTen, cu.BienSo,
                            x.LuotSac, x.Kwh, x.LuotRua, x.TienRua,
                            x.LuotSac + x.LuotRua,
                            balances.GetValueOrDefault(cu.Id));
                    })
                    .ToList();
            }
        }

        return View(vm);
    }

    /// <summary>Nhân viên mở tài khoản tại quầy cho khách không có phiếu sạc (chỉ rửa xe, mua hàng).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Them(string? soDienThoai, string? hoTen, CancellationToken ct)
    {
        var r = await CustomerSignup.CreateAsync(_db, soDienThoai, hoTen, _tenant.TenantId, ct);
        if (r.Customer == null)
        {
            TempData["Error"] = r.Loi;
            return RedirectToAction(nameof(Index));
        }
        if (r.DaCo)
        {
            if (await MyCustomers().AnyAsync(x => x.Id == r.Customer.Id, ct))
            {
                TempData["Success"] = "Số này đã có tài khoản.";
                return RedirectToAction(nameof(ChiTiet), new { id = r.Customer.Id });
            }
            // Khách của nơi khác: không hiện thông tin, khách cứ dùng số này khi rửa xe / mua hàng.
            TempData["Error"] = "Số này đã có tài khoản mở ở nơi khác trên hệ thống. Khách dùng luôn số đó khi rửa xe, mua hàng tại đây, không cần mở lại.";
            return RedirectToAction(nameof(Index));
        }
        _audit.Add("Mở tài khoản khách tại quầy", r.Customer.SoDienThoai);
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = "Đã mở tài khoản. Bấm \"Kích hoạt tài khoản\" để khách quét mã đặt mật khẩu, hoặc cấp mã liên kết Zalo.";
        return RedirectToAction(nameof(ChiTiet), new { id = r.Customer.Id });
    }

    public async Task<IActionResult> ChiTiet(int id) =>
        await DetailAsync(id) is { } vm ? View(vm) : NotFound();

    /// <summary>
    /// Tờ hướng dẫn khách mở ví điểm (kích hoạt tài khoản), in khổ A4 dán tại trạm. Chỉ in cách làm qua Zalo khi OA
    /// phục vụ chủ đầu tư này đã kết nối API — OA chỉ có link thì không trả lời tin, khách làm theo sẽ bị kẹt.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> HuongDan(int? tram, [FromServices] StationScope scope, [FromServices] SiteOptions site, CancellationToken ct)
    {
        var tenantId = _tenant.TenantId!.Value;
        var tenant = await _db.Tenants.AsNoTracking().FirstAsync(t => t.Id == tenantId, ct);
        var stations = (await scope.StationsAsync()).Where(s => s.DangHoatDong).ToList();
        var station = stations.FirstOrDefault(s => s.Id == tram) ?? (stations.Count == 1 ? stations[0] : null);

        await using var sys = _dbf.Create();
        var oa = await ZaloOaResolver.ForTenantAsync(sys, tenantId, ct);
        var oaReady = oa is { OaSecretMaHoa: not null } && (oa.AccessTokenMaHoa != null || oa.RefreshTokenMaHoa != null);

        var loginUrl = site.Url("/Khach/DangNhap");
        return View(new ActivationGuideViewModel
        {
            TenNoiDan = station?.TenTram ?? tenant.Ten,
            DiaChi = station?.DiaChi,
            SoDienThoai = station?.SoDienThoai,
            MauThuongHieu = tenant.MauThuongHieu,
            Trams = stations,
            TramId = station?.Id,
            TenOa = oaReady ? oa!.Ten : null,
            QrZalo = oaReady ? QrImage.DataUri("https://zalo.me/" + oa!.OaId, 10) : null,
            QrDangNhap = QrImage.DataUri(loginUrl, 10),
            LinkDangNhap = site.Host + "/Khach/DangNhap",
            LinkDayDu = "/huong-dan/in" + (tenant.Slug == null ? "" : "?t=" + tenant.Slug),
        });
    }

    /// <summary>
    /// Bảng để bàn cho khách ngồi chờ sạc: Wi-Fi (quét là vào mạng), QR hướng dẫn tích điểm / đổi quà, QR Zalo OA.
    /// In A4 = 2 tấm A5: gấp đôi dựng trên bàn (nửa trên in ngược) hoặc cắt rời cắm kệ mica.
    /// Zalo OA chọn CHỈ qua <see cref="ZaloOaResolver.ForPublicAsync"/> — link tự khai thì không hứa tích điểm qua Zalo.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> BangDeBan(int? tram, string? kieu, [FromServices] StationScope scope, [FromServices] SiteOptions site, CancellationToken ct)
    {
        var tenantId = _tenant.TenantId!.Value;
        var tenant = await _db.Tenants.AsNoTracking().FirstAsync(t => t.Id == tenantId, ct);
        var stations = (await scope.StationsAsync()).Where(s => s.DangHoatDong).ToList();
        var station = stations.FirstOrDefault(s => s.Id == tram) ?? (stations.Count == 1 ? stations[0] : null);

        await using var sys = _dbf.Create();
        var oa = await ZaloOaResolver.ForPublicAsync(sys, station?.MaTram, tenant.Slug, ct);
        var wifi = StationWifi.QrPayload(station?.TenWifi, station?.MatKhauWifi);
        var huongDan = site.Url("/huong-dan" + (tenant.Slug == null ? "" : "?t=" + tenant.Slug));

        return View(new TableCardViewModel
        {
            TenNoiDan = station?.TenTram ?? tenant.Ten,
            SoDienThoai = station?.SoDienThoai,
            MauThuongHieu = tenant.MauThuongHieu,
            Trams = stations,
            TramId = station?.Id,
            GapDoi = kieu != "cat",
            TenWifi = wifi == null ? null : station!.TenWifi,
            MatKhauWifi = wifi == null ? null : station!.MatKhauWifi,
            QrWifi = wifi == null ? null : QrImage.DataUri(wifi, 10),
            QrHuongDan = QrImage.DataUri(huongDan, 10),
            LinkHuongDan = site.Host + "/huong-dan",
            TenOa = oa?.Ten,
            OaNhanPhieu = oa?.NhanPhieu == true,
            QrZalo = oa == null ? null : QrImage.DataUri(oa.Link, 10),
        });
    }

    /// <summary>Cấp mã kích hoạt (cũng dùng để đặt lại mật khẩu khi khách quên).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> KichHoat(int id)
    {
        var c = await MyCustomers().FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        if (!c.DangHoatDong)
        {
            TempData["Error"] = "Tài khoản khách đang bị khóa.";
            return RedirectToAction(nameof(ChiTiet), new { id });
        }
        if (await ResetBlockedAsync(c.Id))
        {
            TempData["Error"] = StaffCustomerReset.BlockedMessage;
            return RedirectToAction(nameof(ChiTiet), new { id });
        }
        var token = CustomerAccountService.IssueActivation(c);
        _audit.Add(c.DaKichHoat ? "Cấp lại mật khẩu khách" : "Kích hoạt tài khoản khách", c.SoDienThoai);
        await _db.SaveChangesAsync();

        var vm = (await DetailAsync(id))!;
        vm.LinkKichHoat = Url.Action("KichHoat", "Khach", new { area = "", t = token }, Request.Scheme);
        vm.QrKichHoat = QrImage.DataUri(vm.LinkKichHoat!, 6);
        vm.HetHanKichHoat = c.KichHoatHetHan;
        return View(nameof(ChiTiet), vm);
    }

    /// <summary>
    /// Cấp mã "LK" (dùng 1 lần, 15 phút) để khách nhắn vào Zalo OA → Zalo đó xem điểm, đổi quà, lấy OTP được.
    /// Quyền ngang cấp mật khẩu nên cùng điều kiện chặn chéo chủ đầu tư.
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> MaLienKetZalo(int id, [FromServices] ZaloLinkService links)
    {
        var c = await MyCustomers().FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        if (!c.DangHoatDong || await ResetBlockedAsync(id))
        {
            TempData["Error"] = c.DangHoatDong ? StaffCustomerReset.BlockedMessage : "Tài khoản khách đang bị khóa.";
            return RedirectToAction(nameof(ChiTiet), new { id });
        }
        var code = await links.CreateCodeAsync(id, null);
        _audit.Add("Cấp mã liên kết Zalo cho khách", c.SoDienThoai);
        await _db.SaveChangesAsync();
        var vm = (await DetailAsync(id))!;
        vm.MaLienKetZalo = code;
        return View(nameof(ChiTiet), vm);
    }

    /// <summary>Gỡ Zalo đang liên kết (chủ số báo Zalo lạ, khách đổi Zalo).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> GoLienKetZalo(int id, [FromServices] ZaloLinkService links)
    {
        var c = await MyCustomers().FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        if (await ResetBlockedAsync(id))
        {
            TempData["Error"] = StaffCustomerReset.BlockedMessage;
            return RedirectToAction(nameof(ChiTiet), new { id });
        }
        await links.UnlinkCustomerAsync(id);
        _audit.Add("Gỡ liên kết Zalo của khách", c.SoDienThoai);
        await _db.SaveChangesAsync();
        TempData["Success"] = "Đã gỡ liên kết Zalo của khách.";
        return RedirectToAction(nameof(ChiTiet), new { id });
    }

    /// <summary>Chủ đầu tư cộng/trừ điểm thủ công (bắt buộc lý do, ghi sổ cái).</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> DieuChinh(int id, int soDiem, string? lyDo)
    {
        var c = await MyCustomers().FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        if (soDiem == 0 || string.IsNullOrWhiteSpace(lyDo))
        {
            TempData["Error"] = "Nhập số điểm (khác 0, số âm để trừ) và lý do điều chỉnh.";
            return RedirectToAction(nameof(ChiTiet), new { id });
        }
        var tenantId = _tenant.TenantId!.Value;
        var available = await WalletLedger.AvailableAsync(_db, id, tenantId);
        if (available + soDiem < 0)
        {
            TempData["Error"] = $"Khách chỉ còn {available:N0} điểm, không trừ được {-soDiem:N0} điểm.";
            return RedirectToAction(nameof(ChiTiet), new { id });
        }
        WalletLedger.Add(_db, tenantId, id, LedgerType.DieuChinh, soDiem, SourceModule.Loyalty, WalletLedger.NewAdjustmentReference(),
            "Điều chỉnh: " + lyDo.Trim(), _tenant.UserName, DateTime.Now, _tenant.UserId);
        _audit.Add("Điều chỉnh điểm khách", $"{c.SoDienThoai}: {soDiem:+#;-#} – {lyDo.Trim()}");
        await _db.SaveChangesAsync();
        TempData["Success"] = $"Đã {(soDiem > 0 ? "cộng" : "trừ")} {Math.Abs(soDiem):N0} điểm.";
        return RedirectToAction(nameof(ChiTiet), new { id });
    }

    private async Task<CustomerDetailViewModel?> DetailAsync(int id)
    {
        var c = await MyCustomers().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return null;
        await RedemptionService.ExpireOverdueAsync(_db, id);
        var ledger = await _db.PointLedgers.AsNoTracking().Where(l => l.CustomerId == id).OrderByDescending(l => l.Id).Take(100).ToListAsync();
        return new CustomerDetailViewModel
        {
            Customer = c,
            SoDu = await _db.PointLedgers.Where(l => l.CustomerId == id).SumAsync(l => l.SoDiem),
            DiemCho = await _db.PointClaims.Where(p => p.CustomerId == id && (p.TrangThai == ClaimStatus.ChoDoiSoat || p.TrangThai == ClaimStatus.CanXemLai)).SumAsync(p => p.DiemDuKien),
            SoCai = ledger,
            Diem12Thang = _db.CurrentTenantId is int tidHang ? await TramHub.Infrastructure.Shared.Wallet.PointExpiry.Earned12MonthsAsync(_db, id, tidHang, DateTime.Now) : 0,
            Phieu = await _db.PointClaims.AsNoTracking().Include(p => p.Station).Where(p => p.CustomerId == id).OrderByDescending(p => p.NgayGui).Take(50).ToListAsync(),
            Ma = await _db.Redemptions.AsNoTracking().Where(r => r.CustomerId == id).OrderByDescending(r => r.NgayDoi).Take(50).ToListAsync(),
            DaLienKetZalo = await _db.ZaloFollowers.AnyAsync(f => f.CustomerId == id),
            ChanCapMatKhau = await ResetBlockedAsync(id),
        };
    }
}
