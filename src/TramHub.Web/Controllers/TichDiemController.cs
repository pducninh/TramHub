using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Text;
using TramHub.Core.Shared.Fleet;
using TramHub.Infrastructure.Shared.Fleet;
using TramHub.Infrastructure.Loyalty;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Web.Controllers;

/// <summary>
/// Khách gửi ảnh phiếu sạc để tích điểm — KHÔNG cần đăng nhập:
/// số điện thoại + ảnh → AI đọc → khách xác nhận (đúng tài khoản / tạo mới, sửa nếu đọc sai) → ghi phiếu.
/// </summary>
[AllowAnonymous]
public class TichDiemController : Controller
{
    private const long MaxImageBytes = 8 * 1024 * 1024;
    public const string GioiThieuCookie = "TramHub_GioiThieu";
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    private readonly ClaimService _claims;
    private readonly IReceiptReader _reader;
    private readonly ClaimDraftProtector _drafts;
    private readonly StorageOptions _storage;
    private readonly SystemDbFactory _dbf;
    private readonly DriverChargeService _drivers;
    private readonly ILogger<TichDiemController> _log;

    public TichDiemController(ClaimService claims, IReceiptReader reader, ClaimDraftProtector drafts,
        StorageOptions storage, SystemDbFactory dbf, DriverChargeService drivers, ILogger<TichDiemController> log)
    {
        _claims = claims;
        _reader = reader;
        _drafts = drafts;
        _storage = storage;
        _dbf = dbf;
        _drivers = drivers;
        _log = log;
    }

    [HttpGet("/TichDiem"), HttpGet("/t/{maTram}")]
    public async Task<IActionResult> Index(string? maTram, string? gt)
    {
        // Link giới thiệu bạn bè (?gt=MÃ): nhớ 30 ngày, dùng khi khách tạo tài khoản bằng phiếu đầu tiên.
        if (ReferralRules.Normalize(gt) is { } ma)
            Response.Cookies.Append(GioiThieuCookie, ma, new CookieOptions
            {
                MaxAge = TimeSpan.FromDays(30), HttpOnly = true, IsEssential = true, SameSite = SameSiteMode.Lax, Secure = Request.IsHttps,
            });
        var vm = new GuiPhieuViewModel();
        if (!string.IsNullOrWhiteSpace(maTram))
        {
            var st = await FindStationByCodeAsync(maTram);
            if (st == null) vm.Loi = "Mã QR không thuộc trạm nào đang tham gia tích điểm. Bạn vẫn có thể gửi phiếu bình thường.";
            else
            {
                vm.MaTram = st.MaTram;
                vm.TenTram = st.TenTram;
                vm.KhungGioUuDai = await LoadPointRateRulesAsync(st);
                await using var db = _dbf.Create();
                vm.NhanAnhTru = await db.FleetCompanies.AnyAsync(c => c.TenantId == st.TenantId && c.DangHoatDong && c.ChoGuiAnhTru);
                // Mục "Hướng dẫn" ở thanh dưới mở đúng ưu đãi, quà và Zalo của chủ trạm này.
                ViewData["HuongDanSlug"] = await db.Tenants.Where(t => t.Id == st.TenantId).Select(t => t.Slug).FirstOrDefaultAsync();
            }
        }
        return View(vm);
    }

    [HttpPost("/TichDiem/Gui"), ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Upload)]
    [RequestSizeLimit(MaxImageBytes + 64 * 1024)]
    public async Task<IActionResult> Gui(string? soDienThoai, string? maTram, string? tenantSlug, IFormFile? anh, CancellationToken ct)
    {
        var slug = string.IsNullOrWhiteSpace(tenantSlug) ? null : TextNormalizer.Slug(tenantSlug);
        var form = new GuiPhieuViewModel { SoDienThoai = soDienThoai, MaTram = maTram };
        int? tenantScope = null;
        if (slug != null)
        {
            await using var db = _dbf.Create();
            tenantScope = await db.Tenants.AsNoTracking()
                .Where(t => t.Slug == slug && t.DangHoatDong)
                .Select(t => (int?)t.Id)
                .FirstOrDefaultAsync(ct);
            if (tenantScope == null)
                return GuiLoi(form, "Trang tích điểm này không còn hoạt động. Vui lòng liên hệ trạm.", slug);
        }

        Station? station = null;
        if (!string.IsNullOrWhiteSpace(maTram))
        {
            station = await FindStationByCodeAsync(maTram);
            form.TenTram = station?.TenTram;
            if (station != null && tenantScope is int tid && station.TenantId != tid)
                return GuiLoi(form, "Trạm đã chọn không thuộc chương trình tích điểm này.", slug);
            if (station != null)
                form.KhungGioUuDai = await LoadPointRateRulesAsync(station);
        }

        var phone = TextNormalizer.Phone(soDienThoai);
        if (phone == null) return GuiLoi(form, "Số điện thoại chưa đúng. Vui lòng nhập số di động 10 chữ số (VD 0912345678).", slug);
        if (anh == null || anh.Length == 0) return GuiLoi(form, "Vui lòng chọn ảnh chụp màn hình chi tiết phiên sạc.", slug);
        if (anh.Length > MaxImageBytes) return GuiLoi(form, "Ảnh quá lớn (tối đa 8 MB).", slug);

        byte[] bytes;
        using (var ms = new MemoryStream())
        {
            await anh.CopyToAsync(ms, ct);
            bytes = ms.ToArray();
        }
        var kind = ImageKinds.Detect(bytes);
        if (kind == null) return GuiLoi(form, "Tệp không phải ảnh JPG, PNG hoặc WEBP.", slug);

        var sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        await using (var db = _dbf.Create())
        {
            if (await db.PointClaims.AnyAsync(c => c.AnhSha256 == sha, ct))
                return GuiLoi(form, "Ảnh này đã được gửi tích điểm trước đó.", slug);
        }

        CleanupTemp();
        var temp = Path.Combine(_storage.TempDir, $"{Guid.NewGuid():N}{kind.Value.Ext}");
        await System.IO.File.WriteAllBytesAsync(temp, bytes, ct);

        AiReadResult ai;
        try
        {
            // Chủ đầu tư hết lượt AI của gói trong tháng → bỏ qua AI, khách nhập tay như khi AI không đọc được.
            var tenantId = tenantScope ?? station?.TenantId;
            var quotaOk = true;
            if (tenantId is int qt)
            {
                await using var qdb = _dbf.Create();
                quotaOk = await AiReceiptQuota.AllowedAsync(qdb, qt, DateTime.Now, ct);
            }
            if (quotaOk) ai = await _reader.ReadAsync(bytes, kind.Value.Mime, ct);
            else
            {
                _log.LogInformation("Chủ đầu tư {TenantId} hết lượt AI đọc phiếu tháng này", tenantId);
                ai = new AiReadResult { Success = false };
            }
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Lỗi đọc ảnh phiếu");
            ai = new AiReadResult { Success = false };
        }

        // Tài xế trong danh sách của trạm gửi ảnh không có mã dịch vụ (lịch sử sạc của GSM, màn hình trụ) → luồng tài xế, không bắt gõ mã.
        if (ai.Success && (ai.Data!.LaPhieuSac == false || string.IsNullOrWhiteSpace(ai.Data.MaPhien))
            && await _drivers.StationsAsync(phone, tenantScope, ct) is { Count: > 0 } trams)
        {
            var tram = station == null ? DriverChargeService.Guess(trams, ai.Data.DiaChi) : trams.FirstOrDefault(x => x.Id == station.Id);
            if (tram != null || station == null)
            {
                TryDelete(temp);
                if (tram == null) return GuiLoi(form, "Chưa rõ bạn sạc ở trạm nào. Quét mã QR tích điểm dán tại trạm rồi gửi lại ảnh.", slug);
                var kq = await _drivers.SubmitAsync(new DriverChargeSubmission { Phone = phone, StationId = tram.Id, TenantScope = tenantScope, Image = bytes }, ct);
                if (kq.Phieu is not { } p) return GuiLoi(form, kq.Loi!, slug);
                TempData[TaiXeKetQua.Khoa] = JsonSerializer.Serialize(TaiXeKetQua.Tu(kq));
                return Redirect("/tai-xe/da-gui");
            }
        }

        if (ai.Success && ai.Data!.LaPhieuSac == false)
        {
            TryDelete(temp);
            return GuiLoi(form, "Ảnh không phải màn hình chi tiết phiên sạc. Vui lòng mở ứng dụng VinFast → Lịch sử sạc → chọn phiên → chụp màn hình chi tiết.", slug);
        }
        if (ai.Success && await _claims.IsClaimedAsync(ai.Data!.MaPhien))
        {
            TryDelete(temp);
            return GuiLoi(form, $"Phiên sạc {SessionIdDecoder.Normalize(ai.Data.MaPhien)} đã được tích điểm trước đó.", slug);
        }
        if (ai.Success && ClaimRules.ValidateSessionTime(SessionIdDecoder.Normalize(ai.Data!.MaPhien), DateTime.Now) is { } timeErr)
        {
            TryDelete(temp);
            return GuiLoi(form, timeErr, slug);
        }

        var draft = new ClaimDraft
        {
            Phone = phone,
            TempFile = Path.GetFileName(temp),
            Sha256 = sha,
            StationId = station?.Id,
            TenantSlug = slug,
            TenantScope = tenantScope,
            AiOk = ai.Success,
            AiJson = ai.Json,
            AiProvider = ai.Provider,
            AiModel = ai.Model,
            Receipt = ai.Data ?? new ReceiptData(),
        };
        var vm = XacNhanPhieuViewModel.From(draft.Receipt);
        vm.KhongCoKhoaAi = ai.NoKey;
        await FillConfirmAsync(vm, draft);
        return View("XacNhan", vm);
    }

    /// <summary>"Không phải tôi" → nhập lại số điện thoại, giữ nguyên ảnh đã gửi.</summary>
    [HttpPost("/TichDiem/DoiSo"), ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Upload)]
    public async Task<IActionResult> DoiSo(XacNhanPhieuViewModel posted, string? soMoi)
    {
        var draft = _drafts.Unprotect(posted.Token);
        if (draft == null) return HetHan();
        var phone = TextNormalizer.Phone(soMoi);
        if (phone != null) draft.Phone = phone;
        posted.Loi = phone == null ? "Số điện thoại mới chưa đúng, vui lòng nhập lại." : null;
        await FillConfirmAsync(posted, draft);
        return View("XacNhan", posted);
    }

    [HttpPost("/TichDiem/XacNhan"), ValidateAntiForgeryToken]
    public async Task<IActionResult> XacNhan(XacNhanPhieuViewModel posted, CancellationToken ct)
    {
        var draft = _drafts.Unprotect(posted.Token);
        if (draft == null) return HetHan();

        var edited = Build(posted, draft.Receipt, out var error);
        if (error == null && !string.IsNullOrWhiteSpace(posted.BienSo) && VehiclePlate.Normalize(posted.BienSo) == null)
            error = "Biển số chưa đúng. Ghi như trên biển xe, VD 51K-123.45 — hoặc để trống.";
        if (error != null)
        {
            posted.Loi = error;
            await FillConfirmAsync(posted, draft);
            return View("XacNhan", posted);
        }

        var tram = await _claims.ResolveStationAsync(edited, draft.StationId, draft.TenantScope, posted.TramId, ct);
        if (tram.CanChon.Count > 0)
        {
            posted.Loi = tram.Problem;
            await FillConfirmAsync(posted, draft);
            return View("XacNhan", posted);
        }

        // Khách nhập tay (AI không đọc được) hoặc sửa số AI đọc → nhân viên kiểm tra lại.
        var suaTay = !draft.AiOk || Differs(draft.Receipt, edited);
        var temp = Path.Combine(_storage.TempDir, Path.GetFileName(draft.TempFile));
        if (!System.IO.File.Exists(temp)) return HetHan();

        var result = await _claims.SubmitAsync(new ClaimSubmission
        {
            Phone = draft.Phone,
            HoTen = posted.HoTen,
            BienSo = posted.BienSo,
            Receipt = edited,
            KhachSuaTay = suaTay,
            StationIdFromLink = draft.StationId,
            TramKhachChon = posted.TramId,
            MaGioiThieu = Request.Cookies[GioiThieuCookie],
            TenantScope = draft.TenantScope,
            TempImagePath = temp,
            ImageSha256 = draft.Sha256,
            AiJson = draft.AiJson,
            AiProvider = draft.AiProvider,
            AiModel = draft.AiModel,
        }, ct);

        var d = result.Decision;
        var kq = new KetQuaPhieuViewModel
        {
            TrangThai = d.Status,
            BiTuChoi = d.BiTuChoi,
            LyDo = d.LyDoTuChoi,
            CanXemLai = d.CanXemLai,
            MaPhien = d.MaPhien,
            DiemDuKien = d.DiemDuKien,
            DiemCong = d.DiemCong,
            PhienSacHomNay = d.BatDauTheoMa?.Date == DateTime.Today,
            SoDuVi = result.SoDuVi,
            TenTram = result.TenTram,
            TenChuDauTu = result.TenChuDauTu,
            KhachMoi = result.KhachMoi,
            DaKichHoat = result.Customer?.DaKichHoat == true,
            SoDienThoaiChe = Masking.Phone(draft.Phone),
            TenantSlug = draft.TenantSlug,
        };
        TempData["KetQuaPhieu"] = JsonSerializer.Serialize(kq);
        return RedirectToAction(nameof(KetQua));
    }

    [HttpGet("/TichDiem/KetQua")]
    public async Task<IActionResult> KetQua()
    {
        if (TempData["KetQuaPhieu"] is not string json) return RedirectToAction(nameof(Index));
        var kq = JsonSerializer.Deserialize<KetQuaPhieuViewModel>(json)!;
        await AttachZaloShellAsync(kq.TenantSlug);
        return View(kq);
    }

    // ---------------------------------------------------------------

    private async Task FillConfirmAsync(XacNhanPhieuViewModel vm, ClaimDraft draft)
    {
        vm.Token = _drafts.Protect(draft);
        vm.TenantSlug = draft.TenantSlug;
        vm.SoDienThoai = draft.Phone;
        vm.AiDocDuoc = draft.AiOk;
        var c = await _claims.FindCustomerAsync(draft.Phone);
        vm.KhachMoi = c == null;
        vm.DaKichHoat = c?.DaKichHoat == true;
        vm.TenKhachChe = c?.HoTen == null ? null : Masking.Name(c.HoTen);
        // Hiện danh sách trạm khi trùng tên, kể cả sau khi khách đã chọn (để còn đổi lại được).
        var doc = draft.Receipt with { MaPhien = vm.MaPhien, DiaChi = vm.DiaChi };
        var tram = await _claims.ResolveStationAsync(doc, draft.StationId, draft.TenantScope, null);
        vm.TramCanChon = tram.CanChon;
        vm.KhongNhanRaTram = tram.KhongNhanRaTram;
        var st = tram.Station ?? tram.CanChon.FirstOrDefault(x => x.Id == vm.TramId);
        if (st == null && draft.StationId is int sid) st = await _claims.GetStationAsync(sid);
        if (st != null) vm.TenTram = st.TenTram;
        vm.CoTheUocTinhDiem = st != null;
        if (st != null)
        {
            await using var db = _dbf.Create();
            var rateRules = await db.PointRateRules.AsNoTracking()
                .Where(r => r.TenantId == st.TenantId && r.DangBat)
                .ToListAsync();
            var start = Combine(vm.Ngay, vm.GioCam) ?? draft.Receipt.BatDau;
            var end = Combine(vm.Ngay, vm.GioRut) ?? draft.Receipt.KetThuc;
            vm.HeSoDiem = await FleetLookup.MultiplierAsync(db, st.TenantId, draft.Phone);
            vm.DiemUocTinh = PointRules.Estimate(ReceiptJson.ParseVnNumber(vm.Kwh) ?? 0, start, end, rateRules, st.Id, vm.HeSoDiem);
        }
        if (c != null)
        {
            await using var db = _dbf.Create();
            vm.XeDaDung = (await CustomerVehicles.ListAsync(db, c.Id)).Select(v => VehiclePlate.Format(v.BienSo)).ToList();
        }
        await AttachZaloShellAsync(draft.TenantSlug);
    }

    private async Task<List<PointRateRule>> LoadPointRateRulesAsync(Station station)
    {
        await using var db = _dbf.Create();
        return await db.PointRateRules.AsNoTracking().ConHien(DateTime.Today)
            .Where(r => r.TenantId == station.TenantId && r.DangBat && (r.StationId == null || r.StationId == station.Id))
            .OrderByDescending(r => r.StationId != null)
            .ThenBy(r => r.UuTien)
            .ThenBy(r => r.TuGio)
            .ToListAsync();
    }

    private async Task AttachZaloShellAsync(string? tenantSlug)
    {
        if (string.IsNullOrWhiteSpace(tenantSlug)) return;
        await using var db = _dbf.Create();
        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Slug == tenantSlug && t.DangHoatDong);
        if (tenant != null)
            ViewData["ZaloShell"] = ZaloAppShell.From(tenant, "tich-diem", false);
    }

    private static ReceiptData Build(XacNhanPhieuViewModel p, ReceiptData ai, out string? error)
    {
        error = null;
        var ma = SessionIdDecoder.Normalize(p.MaPhien);
        if (ma == null)
        {
            error = "Mã dịch vụ phải gồm 24 ký tự (chữ số và chữ a–f) như trên ảnh. Vui lòng kiểm tra lại.";
            return ai;
        }
        var start = Combine(p.Ngay, p.GioCam);
        var end = Combine(p.Ngay, p.GioRut);
        if (end != null && start != null && end < start) end = end.Value.AddDays(1); // sạc qua nửa đêm
        return ai with
        {
            MaPhien = ma,
            BatDau = start,
            KetThuc = end,
            Kwh = ReceiptJson.ParseVnNumber(p.Kwh),
            TongTien = ReceiptJson.ParseVnNumber(p.TongTien),
            DiaChi = string.IsNullOrWhiteSpace(p.DiaChi) ? null : p.DiaChi.Trim(),
        };
    }

    private static bool Differs(ReceiptData a, ReceiptData b) =>
        SessionIdDecoder.Normalize(a.MaPhien) != b.MaPhien
        || Minute(a.BatDau) != Minute(b.BatDau)
        || Minute(a.KetThuc) != Minute(b.KetThuc)
        || a.Kwh != b.Kwh
        || a.TongTien != b.TongTien
        || TextNormalizer.Key(a.DiaChi) != TextNormalizer.Key(b.DiaChi);

    private static DateTime? Minute(DateTime? d) => d == null ? null : new DateTime(d.Value.Year, d.Value.Month, d.Value.Day, d.Value.Hour, d.Value.Minute, 0);

    private static DateTime? Combine(DateTime? day, string? time) =>
        day != null && TimeSpan.TryParseExact(time?.Trim(), new[] { @"h\:mm", @"hh\:mm", @"h\:mm\:ss", @"hh\:mm\:ss" }, CultureInfo.InvariantCulture, out var t)
            ? day.Value.Date + t
            : null;

    private async Task<Station?> FindStationByCodeAsync(string code)
    {
        await using var db = _dbf.Create();
        var c = code.Trim();
        return await db.Stations.AsNoTracking().FirstOrDefaultAsync(s => s.MaTram == c && s.DangHoatDong);
    }

    private IActionResult GuiLoi(GuiPhieuViewModel vm, string message, string? tenantSlug = null)
    {
        if (!string.IsNullOrWhiteSpace(tenantSlug))
        {
            TempData["ZaloAppError"] = message;
            TempData["ZaloAppPhone"] = vm.SoDienThoai;
            return Redirect($"/s/{tenantSlug}");
        }
        vm.Loi = message;
        return View("Index", vm);
    }

    private IActionResult HetHan()
    {
        TempData["Error"] = "Phiên gửi phiếu đã quá 30 phút. Vui lòng gửi lại ảnh.";
        return RedirectToAction(nameof(Index));
    }

    private void CleanupTemp() => _storage.CleanupTemp();

    private static void TryDelete(string path)
    {
        try { if (System.IO.File.Exists(path)) System.IO.File.Delete(path); } catch { /* bỏ qua */ }
    }
}
