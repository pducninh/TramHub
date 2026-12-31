using TramHub.Core.Channels.Zalo;
using TramHub.Core.Shared;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared.Text;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Data.Security;
using TramHub.Infrastructure.Loyalty;
using TramHub.Infrastructure.Shared;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Shared.Payments;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Shared.Wallet;

namespace TramHub.Web.Controllers;

/// <summary>Ví điểm & đổi quà của khách — bắt buộc đăng nhập (cookie khách riêng).</summary>
[Authorize(Policy = CustomerAuth.Policy)]
public class KhachController : Controller
{
    private readonly CustomerAccountService _accounts;
    private readonly RedemptionService _redeem;
    private readonly SystemDbFactory _dbf;
    private readonly StorageOptions _storage;
    private readonly ZaloLinkService _zaloLinks;
    private readonly ZaloOtpDelivery _otpDelivery;
    private readonly OtpService _otp;
    private readonly SiteOptions _site;
    private readonly ILogger<KhachController> _log;

    public KhachController(CustomerAccountService accounts, RedemptionService redeem, SystemDbFactory dbf, StorageOptions storage,
        ZaloLinkService zaloLinks, ZaloOtpDelivery otpDelivery, OtpService otp, SiteOptions site, ILogger<KhachController> log)
    {
        _log = log;
        _accounts = accounts;
        _redeem = redeem;
        _dbf = dbf;
        _storage = storage;
        _zaloLinks = zaloLinks;
        _otpDelivery = otpDelivery;
        _otp = otp;
        _site = site;
    }

    private int Me => CustomerAuth.CustomerId(User) ?? throw new InvalidOperationException("Chưa đăng nhập.");

    // ---------------- Đăng nhập / kích hoạt ----------------

    [AllowAnonymous, HttpGet]
    public IActionResult DangNhap(string? returnUrl) => View(new KhachDangNhapViewModel { ReturnUrl = returnUrl });

    /// <summary>
    /// Hướng dẫn mở tài khoản không cần xe điện. Trang KHÔNG tự tạo tài khoản: web không xác minh được chủ số điện thoại,
    /// nên khách làm trên Zalo OA (liên kết luôn) hoặc nhờ nhân viên.
    /// </summary>
    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> DangKy(string? t, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var oa = await ZaloOaResolver.ForPublicAsync(db, null, t, ct);
        return View(oa is { NhanPhieu: true } ? oa : null); // OA chưa kết nối thì không trả lời được lệnh DANG KY
    }

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Login)]
    public async Task<IActionResult> DangNhap(KhachDangNhapViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);
        var phone = TextNormalizer.Phone(vm.SoDienThoai);
        var r = phone == null
            ? ServiceResult<Customer>.Fail("Số điện thoại chưa đúng.")
            : await _accounts.LoginAsync(phone, vm.MatKhau);
        if (!r.Ok)
        {
            ModelState.AddModelError(string.Empty, r.Error!);
            return View(vm);
        }
        await SignInAsync(r.Value!);
        return LocalRedirect(Url.IsLocalUrl(vm.ReturnUrl) ? vm.ReturnUrl! : Url.Action(nameof(Index))!);
    }

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DangXuat()
    {
        await HttpContext.SignOutAsync(CustomerAuth.Scheme);
        return Redirect("/TichDiem");
    }

    /// <summary>Khách quét QR nhân viên cấp tại quầy (hạn 10 phút) → đặt mật khẩu.</summary>
    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> KichHoat(string? t)
    {
        var c = await _accounts.FindByActivationAsync(t);
        if (c == null) return View("KichHoatHetHan");
        return View(new KichHoatViewModel { Token = t!, SoDienThoaiChe = Masking.Phone(c.SoDienThoai) });
    }

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Login)]
    public async Task<IActionResult> KichHoat(KichHoatViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);
        var r = await _accounts.ActivateAsync(vm.Token, vm.MatKhau);
        if (!r.Ok)
        {
            ModelState.AddModelError(string.Empty, r.Error!);
            return View(vm);
        }
        await SignInAsync(r.Value!);
        await NotifyPasswordChangedAsync(r.Value!.Id);
        var thuong = await GrantActivationBonusAsync(r.Value!.Id);
        TempData["Success"] = "Đã kích hoạt tài khoản. Từ nay bạn đăng nhập bằng số điện thoại và mật khẩu vừa đặt."
            + (thuong == null ? "" : $" 🎁 Bạn được tặng {thuong.SoDiem} điểm chào mừng của {thuong.TenChuDauTu}.");
        return RedirectToAction(nameof(Index));
    }

    // ---------------- Đăng nhập bằng mã OTP qua Zalo (kích hoạt / quên mật khẩu) ----------------

    [AllowAnonymous, HttpGet]
    public IActionResult DangNhapOtp(bool datLai = false, string? sdt = null) =>
        View(new KhachOtpViewModel { DatLai = datLai, SoDienThoai = sdt, DaGui = !string.IsNullOrEmpty(sdt) });

    /// <summary>Gửi mã tới Zalo đã liên kết. Không nói rõ số có tồn tại hay không (chống dò số).</summary>
    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Login)]
    public async Task<IActionResult> GuiOtp(KhachOtpViewModel vm, CancellationToken ct)
    {
        var phone = TextNormalizer.Phone(vm.SoDienThoai);
        if (phone == null)
        {
            vm.Loi = "Số điện thoại chưa đúng. Vui lòng nhập số di động 10 chữ số.";
            return View("DangNhapOtp", vm);
        }
        var r = await _otpDelivery.SendAsync(phone, ct);
        vm.SoDienThoai = phone;
        vm.DaGui = true;
        vm.ThongBao = r switch
        {
            OtpDeliveryResult.DaGui => "Đã gửi mã 6 số tới Zalo của bạn. Mở Zalo để xem mã (hiệu lực 5 phút).",
            OtpDeliveryResult.QuaGioiHan => "Bạn đã lấy mã quá nhiều lần trong 1 giờ. Vui lòng thử lại sau.",
            _ => "Nếu số này đã liên kết Zalo, mã đã được gửi. Chưa nhận được? Mở Zalo, nhắn \"otp\" tới Zalo OA của trạm để nhận mã.",
        };
        return View("DangNhapOtp", vm);
    }

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Login)]
    public async Task<IActionResult> XacNhanOtp(KhachOtpViewModel vm)
    {
        var phone = TextNormalizer.Phone(vm.SoDienThoai);
        var r = phone == null ? ServiceResult<Customer>.Fail("Số điện thoại chưa đúng.") : await _otp.VerifyAsync(phone, vm.MaOtp);
        if (!r.Ok)
        {
            vm.DaGui = true;
            vm.Loi = r.Error;
            vm.MaOtp = null;
            return View("DangNhapOtp", vm);
        }
        var c = r.Value!;
        if (!c.DaKichHoat || vm.DatLai)
        {
            // Đã xác minh chủ số qua Zalo → đặt mật khẩu (kích hoạt lần đầu / quên mật khẩu).
            var token = await _accounts.IssueActivationAsync(c.Id);
            return token == null ? RedirectToAction(nameof(DangNhap)) : RedirectToAction(nameof(KichHoat), new { t = token });
        }
        await SignInAsync(c);
        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Báo qua Zalo của chính khách mỗi khi mật khẩu được đặt (kích hoạt tại quầy / quên mật khẩu) — nếu ai khác làm
    /// (nhân viên tự quét mã, người lấy được máy), khách biết ngay để lấy OTP đặt lại. Lỗi gửi không chặn việc kích hoạt.
    /// </summary>
    private async Task<TramHub.Infrastructure.Shared.Wallet.WelcomeBonus.Granted?> GrantActivationBonusAsync(int customerId)
    {
        try { return await _accounts.GrantActivationBonusAsync(customerId); }
        catch (Exception ex)
        {
            _log.LogError(ex, "Không cộng được thưởng kích hoạt cho khách {CustomerId}", customerId);
            return null;
        }
    }

    private async Task NotifyPasswordChangedAsync(int customerId)
    {
        try
        {
            await using var db = _dbf.Create();
            var text = ZaloText.PasswordChanged(DateTime.Now, _site.Url("/Khach/DangNhapOtp?datLai=true"));
            if (await ZaloSecurityNotice.PasswordChangedAsync(db, customerId, text) > 0) await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Không xếp hàng được tin báo đổi mật khẩu cho khách {CustomerId}", customerId);
        }
    }

    private Task SignInAsync(Customer c) =>
        HttpContext.SignInAsync(CustomerAuth.Scheme, CustomerAuth.Principal(c), new AuthenticationProperties { IsPersistent = true });

    // ---------------- Ví & lịch sử ----------------

    public async Task<IActionResult> Index()
    {
        await using var db = _dbf.Create();
        await RedemptionService.ExpireOverdueAsync(db, Me);
        var c = await db.Customers.AsNoTracking().FirstAsync(x => x.Id == Me);
        var claims = await db.PointClaims.AsNoTracking().Include(x => x.Station)
            .Where(x => x.CustomerId == Me).OrderByDescending(x => x.NgayGui).Take(30).ToListAsync();
        var vm = new ViKhachViewModel
        {
            SoDienThoai = c.SoDienThoai,
            HoTen = c.HoTen,
            Vi = await LoyaltyWallets.ListAsync(db, Me),
            PhieuGanDay = claims,
            PhieuTaiXe = await db.DriverCharges.AsNoTracking().Include(x => x.Station)
                .Where(x => x.CustomerId == Me && x.TrangThai != DriverChargeStatus.DaCongDiem).OrderByDescending(x => x.GuiLuc).Take(10).ToListAsync(),
            SoMaChuaDung = await db.Redemptions.CountAsync(r => r.CustomerId == Me && r.TrangThai == RedemptionStatus.ChuaDung),
        };
        var tids = claims.Select(x => x.TenantId).Distinct().ToList();
        vm.TenChuDauTu = await db.Tenants.Where(t => tids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Ten);
        vm.ZaloDaLienKet = await _zaloLinks.LinkedOaNamesAsync(Me, null);
        vm.MaLienKetZalo = TempData["MaLienKetZalo"] as string;
        vm.Xe = await CustomerVehicles.ListAsync(db, Me);
        vm.MaGioiThieu = await TramHub.Infrastructure.Shared.Wallet.Referrals.EnsureCodeAsync(db, Me);
        vm.LinkGioiThieu = _site.Url("/TichDiem?gt=" + vm.MaGioiThieu);
        vm.ViTien = await MoneyWalletsAsync(db, c, vm.Vi.Select(v => v.TenantId));
        vm.SoBanDaGioiThieu = await db.Customers.CountAsync(x => x.GioiThieuBoiId == Me);
        return View(vm);
    }

    // ---------------- Ví tiền nạp trước ----------------

    private static async Task<List<ViTienDong>> MoneyWalletsAsync(AppDbContext db, Customer c, IEnumerable<int> noiCoDiem, int? chi = null)
    {
        var soDu = await db.MoneyLedgers.Where(l => l.CustomerId == c.Id).GroupBy(l => l.TenantId)
            .Select(g => new { g.Key, Tien = g.Sum(l => l.SoTien) }).ToDictionaryAsync(x => x.Key, x => x.Tien);
        var ids = chi is int mot ? [mot] : soDu.Keys.Union(noiCoDiem)
            .Union(await db.CarWashSessions.Where(s => s.CustomerId == c.Id).Select(s => s.TenantId).Distinct().ToListAsync())
            .Union(c.TaoTaiTenantId is int noiMo ? [noiMo] : []).ToList();
        return (await db.Tenants.AsNoTracking().Where(t => ids.Contains(t.Id)).OrderBy(t => t.Ten).ToListAsync())
            .Select(t => new ViTienDong(t.Id, t.Ten, t.Slug, soDu.GetValueOrDefault(t.Id), MoneyWalletRules.ChoNap(t, DateTime.Now)))
            .Where(v => v.SoDu > 0 || v.ChoNap).ToList();
    }

    /// <summary>Nạp tiền và lịch sử ví tiền ở một chủ trạm (<paramref name="id"/>).</summary>
    [HttpGet]
    public async Task<IActionResult> NapTien(int id, string? ma, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var c = await db.Customers.AsNoTracking().FirstAsync(x => x.Id == Me, ct);
        var vi = (await MoneyWalletsAsync(db, c, [], id)).FirstOrDefault();
        if (vi == null)
        {
            TempData["Error"] = "Trạm này chưa nhận nạp tiền vào ví.";
            return RedirectToAction(nameof(Index));
        }
        var cauHinh = await db.CarWashSettings.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == id, ct);
        var vm = new NapTienViewModel
        {
            Vi = vi,
            CoTaiKhoanNhan = cauHinh is { CoVietQr: true },
            TuNhanTien = cauHinh is { TuNhanTien: true },
            LichSu = await db.MoneyLedgers.AsNoTracking().Where(l => l.CustomerId == c.Id && l.TenantId == id).OrderByDescending(l => l.Id).Take(30).ToListAsync(ct),
        };
        if (ma != null && vm.CoTaiKhoanNhan)
            vm.YeuCau = await db.MoneyTopUps.AsNoTracking().FirstOrDefaultAsync(t => t.Ma == ma && t.CustomerId == c.Id && t.TenantId == id, ct);
        if (vm.YeuCau is { TrangThai: MoneyTopUpStatus.ChoTien } y)
        {
            vm.NganHang = cauHinh!.BankName ?? VietBanks.FindByBin(cauHinh.BankBin)?.ShortName ?? cauHinh.BankBin;
            vm.SoTaiKhoan = cauHinh.BankAccountNo;
            vm.ChuTaiKhoan = cauHinh.BankAccountName;
            if (VietQrBuilder.BuildPayload(cauHinh.BankBin, cauHinh.BankAccountNo, y.SoTien, y.Ma) is { } qr) vm.Qr = QrImage.DataUri(qr, 7);
        }
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Public)]
    public async Task<IActionResult> NapTien(int id, string? soTien, [FromServices] MoneyWallet wallet, CancellationToken ct)
    {
        await using (var db = _dbf.Create())
        {
            if (!await db.CarWashSettings.AnyAsync(s => s.TenantId == id && s.BankBin != null && s.BankAccountNo != null, ct))
            {
                TempData["Error"] = "Trạm chưa nhận chuyển khoản. Bạn nạp tiền mặt tại quầy.";
                return RedirectToAction(nameof(NapTien), new { id });
            }
        }
        var tien = TramHub.Core.Pos.PosRules.ParseVnd(soTien);
        var r = tien == null ? ServiceResult<MoneyTopUp>.Fail("Số tiền chưa đúng.") : await wallet.RequestTopUpAsync(Me, id, tien.Value, ct);
        if (r.Ok) return RedirectToAction(nameof(NapTien), new { id, ma = r.Value!.Ma });
        TempData["Error"] = r.Error;
        return RedirectToAction(nameof(NapTien), new { id });
    }

    /// <summary>Trang mã QR hỏi định kỳ: tiền đã vào ví chưa.</summary>
    [HttpGet]
    public async Task<IActionResult> NapTienTrangThai(string ma, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var me = Me;
        return Json(new { daNap = await db.MoneyTopUps.AnyAsync(t => t.Ma == ma && t.CustomerId == me && t.TrangThai == MoneyTopUpStatus.DaNap, ct) });
    }

    // ---------------- Đánh giá trạm ----------------

    /// <summary>Khách chỉ đánh giá trạm đã sạc (phiếu được xác nhận) hoặc đã mua hàng ở đó.</summary>
    private static async Task<Station?> ReviewableStationAsync(AppDbContext db, string? maTram, int me, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(maTram)) return null;
        var st = await db.Stations.AsNoTracking().FirstOrDefaultAsync(s => s.MaTram == maTram.Trim().ToUpper() && s.DangHoatDong, ct);
        if (st == null) return null;
        var daDung = await db.PointClaims.AnyAsync(c => c.CustomerId == me && c.StationId == st.Id && c.TrangThai == ClaimStatus.DaXacNhan, ct)
                     || await db.PosOrders.AnyAsync(o => o.CustomerId == me && o.StationId == st.Id && o.TrangThai == TramHub.Core.Pos.PosOrderStatus.DaThanhToan, ct);
        return daDung ? st : null;
    }

    // ---------------- Xóa tài khoản (quyền xóa dữ liệu cá nhân) ----------------

    private async Task<XoaTaiKhoanViewModel> DeleteInfoAsync(AppDbContext db, Customer c) => new()
    {
        SoDienThoaiChe = Masking.Phone(c.SoDienThoai),
        TongDiem = await db.PointLedgers.Where(l => l.CustomerId == c.Id).SumAsync(l => (int?)l.SoDiem) ?? 0,
        SoMaChuaDung = await db.Redemptions.CountAsync(r => r.CustomerId == c.Id && r.TrangThai == RedemptionStatus.ChuaDung),
        TienConLai = await CustomerErasure.MoneyLeftAsync(db, c.Id),
    };

    [HttpGet]
    public async Task<IActionResult> XoaTaiKhoan()
    {
        await using var db = _dbf.Create();
        var c = await db.Customers.AsNoTracking().FirstAsync(x => x.Id == Me);
        return View(await DeleteInfoAsync(db, c));
    }

    /// <summary>Bắt buộc nhập lại mật khẩu (người cầm máy đang đăng nhập sẵn không xóa được tài khoản của người khác).</summary>
    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Login)]
    public async Task<IActionResult> XoaTaiKhoan(string? matKhau, CancellationToken ct)
    {
        var me = Me;
        string phone;
        await using (var db = _dbf.Create())
            phone = (await db.Customers.AsNoTracking().FirstAsync(x => x.Id == me, ct)).SoDienThoai;

        var check = await _accounts.LoginAsync(phone, matKhau ?? string.Empty);
        if (!check.Ok)
        {
            await using var db = _dbf.Create();
            var vm = await DeleteInfoAsync(db, await db.Customers.AsNoTracking().FirstAsync(x => x.Id == me, ct));
            vm.Loi = check.Error == "Số điện thoại hoặc mật khẩu không đúng." ? "Mật khẩu không đúng." : check.Error;
            return View(vm);
        }

        await using (var db = _dbf.Create())
            if (await CustomerErasure.MoneyLeftAsync(db, me, ct) != 0) return RedirectToAction(nameof(XoaTaiKhoan)); // trang nói rõ còn bao nhiêu tiền

        List<string> files;
        await using (var db = _dbf.Create())
            files = await CustomerErasure.EraseAsync(db, _storage, me, DateTime.Now, ct);
        CustomerErasure.DeleteFiles(files);
        _log.LogInformation("Khách #{CustomerId} tự xóa tài khoản ({SoAnh} ảnh phiếu đã xóa)", me, files.Count);

        await HttpContext.SignOutAsync(CustomerAuth.Scheme);
        return RedirectToAction(nameof(DaXoaTaiKhoan));
    }

    [AllowAnonymous, HttpGet]
    public IActionResult DaXoaTaiKhoan() => View();

    [HttpGet]
    public async Task<IActionResult> DanhGia(string? tram, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var st = await ReviewableStationAsync(db, tram, Me, ct);
        if (st == null)
        {
            TempData["Error"] = "Bạn chỉ đánh giá được trạm mình đã sạc (phiếu tích điểm đã được xác nhận) hoặc đã mua hàng.";
            return RedirectToAction(nameof(Index));
        }
        var old = await db.StationReviews.AsNoTracking().FirstOrDefaultAsync(r => r.StationId == st.Id && r.CustomerId == Me, ct);
        ViewBag.Tram = st;
        return View(old ?? new StationReview { StationId = st.Id, SoSao = 5 });
    }

    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Login)]
    public async Task<IActionResult> DanhGia(string? tram, int soSao, string? nhanXet, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var st = await ReviewableStationAsync(db, tram, Me, ct);
        if (st == null || !ReviewRules.ValidStars(soSao)) return RedirectToAction(nameof(Index));
        var r = await db.StationReviews.FirstOrDefaultAsync(x => x.StationId == st.Id && x.CustomerId == Me, ct);
        if (r == null)
        {
            r = new StationReview { TenantId = st.TenantId, StationId = st.Id, CustomerId = Me };
            db.StationReviews.Add(r);
        }
        else r.SuaLuc = DateTime.Now;
        r.SoSao = soSao;
        var text = nhanXet?.Trim();
        r.NhanXet = string.IsNullOrEmpty(text) ? null : text.Length > ReviewRules.MaxNhanXet ? text[..ReviewRules.MaxNhanXet] : text;
        await db.SaveChangesAsync(ct);
        TempData["Success"] = "Cảm ơn bạn đã đánh giá!";
        return Redirect("/tram/" + Uri.EscapeDataString(st.MaTram) + "#danh-gia");
    }

    // ---------------- Xe của tôi ----------------

    /// <summary>Thêm xe mới hoặc chọn xe đã có làm "xe đang dùng" (phiếu không ghi biển số sẽ gắn xe này).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DungXe(string? bienSo, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var c = await db.Customers.FirstAsync(x => x.Id == Me, ct);
        var r = await CustomerVehicles.UseAsync(db, c, bienSo, DateTime.Now, boXeCuNhat: false, ct);
        switch (r)
        {
            case VehicleUseResult.KhongHopLe:
                TempData["Error"] = "Biển số chưa đúng. Ghi như trên biển xe, VD 51K-123.45.";
                break;
            case VehicleUseResult.QuaGioiHan:
                TempData["Error"] = $"Bạn đã lưu đủ {CustomerVehicle.ToiDaMoiKhach} xe. Xóa bớt một xe rồi thêm lại.";
                break;
            default:
                await db.SaveChangesAsync(ct);
                TempData["Success"] = $"Đang dùng xe {c.BienSo}.";
                break;
        }
        return RedirectToAction(nameof(Index), null, "xe");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> XoaXe(string? bienSo, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        if (await CustomerVehicles.RemoveAsync(db, Me, bienSo, ct))
        {
            await db.SaveChangesAsync(ct);
            TempData["Success"] = "Đã xóa xe khỏi danh sách.";
        }
        return RedirectToAction(nameof(Index), null, "xe");
    }

    /// <summary>Ảnh phiếu của chính khách.</summary>
    public async Task<IActionResult> Anh(long id)
    {
        await using var db = _dbf.Create();
        var path = await db.PointClaims.Where(c => c.Id == id && c.CustomerId == Me).Select(c => c.AnhPath).FirstOrDefaultAsync();
        return ReceiptFile.Serve(this, _storage, path);
    }

    // ---------------- Liên kết Zalo ----------------

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TaoMaLienKetZalo()
    {
        TempData["MaLienKetZalo"] = await _zaloLinks.CreateCodeAsync(Me, null);
        return RedirectToAction(nameof(Index), null, "zalo");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> HuyLienKetZalo()
    {
        await _zaloLinks.UnlinkCustomerAsync(Me);
        TempData["Success"] = "Đã hủy liên kết Zalo.";
        return RedirectToAction(nameof(Index));
    }

    // ---------------- Đổi quà ----------------

    public async Task<IActionResult> Qua(int id)
    {
        await using var db = _dbf.Create();
        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
        if (tenant == null) return NotFound();
        var vm = new QuaKhachViewModel
        {
            TenantId = id,
            TenChuDauTu = tenant.Ten,
            SoDu = await WalletLedger.AvailableAsync(db, Me, id),
            Qua = tenant.DangHoatDong
                ? await LoyaltyCatalog.OpenRewards(db, id).ToListAsync()
                : new(),
        };
        ViewData[RewardPlaces.ViewDataKey] = await RewardPlaces.LoadAsync(db, vm.Qua.Select(q => q.QuanId));
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DoiQua(int rewardId, int tenantId)
    {
        var r = await _redeem.RedeemAsync(Me, rewardId);
        if (!r.Ok)
        {
            TempData["Error"] = r.Error;
            return RedirectToAction(nameof(Qua), new { id = tenantId });
        }
        TempData["Success"] = $"Đổi quà thành công! Đưa mã {RedemptionCode.Display(r.Value!.MaKhuyenMai)} cho nhân viên khi sử dụng.";
        return RedirectToAction(nameof(Ma));
    }

    public async Task<IActionResult> Ma()
    {
        await using var db = _dbf.Create();
        await RedemptionService.ExpireOverdueAsync(db, Me);
        var list = await db.Redemptions.AsNoTracking().Where(r => r.CustomerId == Me)
            .OrderBy(r => r.TrangThai).ThenByDescending(r => r.NgayDoi).Take(100).ToListAsync();
        var tids = list.Select(r => r.TenantId).Distinct().ToList();
        var names = await db.Tenants.Where(t => tids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Ten);
        var rids = list.Select(r => r.RewardId).Distinct().ToList();
        var quanOf = await db.Rewards.Where(x => rids.Contains(x.Id) && x.QuanId != null).ToDictionaryAsync(x => x.Id, x => x.QuanId);
        var places = await RewardPlaces.LoadAsync(db, quanOf.Values);
        return View(list.Select(r => new MaKhachItem
        {
            Ma = r,
            TenChuDauTu = names.GetValueOrDefault(r.TenantId, ""),
            NoiNhan = quanOf.GetValueOrDefault(r.RewardId) is int q ? places.GetValueOrDefault(q) : null,
            QrDataUri = r.TrangThai == RedemptionStatus.ChuaDung ? QrImage.DataUri(RedemptionCode.Display(r.MaKhuyenMai), 6) : null,
        }).ToList());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> HuyMa(long id)
    {
        var r = await _redeem.CancelAsync(Me, id);
        TempData[r.Ok ? "Success" : "Error"] = r.Ok ? $"Đã hủy mã và hoàn {r.Value!.SoDiem:N0} điểm." : r.Error;
        return RedirectToAction(nameof(Ma));
    }
}

/// <summary>Trả ảnh phiếu từ App_Data (ngoài wwwroot).</summary>
public static class ReceiptFile
{
    public static IActionResult Serve(ControllerBase c, StorageOptions storage, string? relative)
    {
        if (string.IsNullOrEmpty(relative)) return c.NotFound();
        string full;
        try { full = storage.Resolve(relative); }
        catch (InvalidOperationException) { return c.NotFound(); }
        if (!System.IO.File.Exists(full)) return c.NotFound();
        var mime = Path.GetExtension(full).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "image/jpeg",
        };
        c.Response.Headers.CacheControl = "private, max-age=3600";
        return c.PhysicalFile(full, mime);
    }
}
