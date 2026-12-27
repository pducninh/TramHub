using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TramHub.Core.CarWash;
using TramHub.Core.Channels.Zalo;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Shared.Wallet;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared.Billing;

namespace TramHub.Infrastructure.CarWash;

/// <summary>
/// Tự nhận tiền chuyển khoản rửa xe qua SePay, mỗi chủ trạm một khóa riêng. Tiền về → lưu giao dịch và đánh dấu lượt
/// đã trả tiền TRƯỚC, rồi mới bật máy: máy không chạy được (khoang bận, mất mạng) thì lượt vẫn giữ, khách bấm bật lại.
/// </summary>
public sealed class CarWashPaymentService
{
    private const string NguoiXacNhan = "SePay (tự động)";

    private readonly SystemDbFactory _dbf;
    private readonly CarWashService _wash;
    private readonly TimeProvider _clock;
    private readonly ILogger<CarWashPaymentService> _log;

    public CarWashPaymentService(SystemDbFactory dbf, CarWashService wash, TimeProvider clock, ILogger<CarWashPaymentService> log)
    {
        _dbf = dbf;
        _wash = wash;
        _clock = clock;
        _log = log;
    }

    private DateTime Now => _clock.GetLocalNow().DateTime;

    /// <summary>Khóa SePay gửi có đúng của chủ trạm này không (so sánh thời gian hằng số, chỉ có bản băm).</summary>
    public async Task<bool> AuthenticateAsync(int tenantId, string? key, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(key)) return false;
        await using var db = _dbf.Create();
        var hash = await db.CarWashSettings.AsNoTracking().Where(s => s.TenantId == tenantId).Select(s => s.SePayKhoaHash).FirstOrDefaultAsync(ct);
        return CarWashRules.VerifyDeviceSecret(key, hash);
    }

    public static BankTxInput? Parse(JsonElement e) => BankReconciler.ParseSePay(e, "SePay");

    /// <summary>Xử lý một tin báo. Trả null khi không cần lưu (tiền ra) hoặc đã nhận trước đó.</summary>
    public async Task<CarWashPaymentResult?> ProcessAsync(int tenantId, BankTxInput input, CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var now = Now;
        var setting = await db.CarWashSettings.FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
        if (setting == null) return null;
        setting.SePayTinCuoiLuc = now;

        var ma = Cut($"{input.Nguon}-{input.MaNguon}", 100)!;
        if (!input.LaTienVao || input.SoTien <= 0
            || await db.CarWashPayments.AsNoTracking().AnyAsync(p => p.TenantId == tenantId && p.MaGiaoDich == ma, ct))
        {
            await db.SaveChangesAsync(ct);
            return null;
        }

        var pay = new CarWashPayment
        {
            TenantId = tenantId, MaGiaoDich = ma, SoTien = input.SoTien, NoiDung = Cut(input.NoiDung, 500),
            ThoiGianGiaoDich = input.ThoiGian, NhanLuc = now,
        };
        db.CarWashPayments.Add(pay);
        var batMay = await MatchAsync(db, setting, pay, input, now, ct);

        if (pay.KetQua is CarWashPaymentResult.ThieuTien or CarWashPaymentResult.LuotKhongCho or CarWashPaymentResult.KhongThayLuot)
            ZaloNotify.Owners(db, tenantId, ZaloKinds.TienRuaXe,
                $"⚠️ Tiền rửa xe {CarWashRules.FormatMoney(pay.SoTien)} cần xem lại: {pay.GhiChu}\nXem ở mục Rửa xe → Tiền chuyển khoản.");

        // Khoản không liên quan rửa xe chỉ giữ ngắn hạn.
        var cu = now.AddDays(-CarWashPaymentRules.NgayGiuKhoanLa);
        db.CarWashPayments.RemoveRange(await db.CarWashPayments
            .Where(p => p.TenantId == tenantId && p.NhanLuc < cu
                        && (p.KetQua == CarWashPaymentResult.KhongCoMa || p.KetQua == CarWashPaymentResult.KhacTaiKhoan))
            .OrderBy(p => p.Id).Take(100).ToListAsync(ct));

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // SePay gửi lặp cùng lúc: lượt kia đã lưu. Lỗi khác thì ném ra để SePay gửi lại.
            await using var check = _dbf.Create();
            if (!await check.CarWashPayments.AsNoTracking().AnyAsync(p => p.TenantId == tenantId && p.MaGiaoDich == ma, ct)) throw;
            return null;
        }

        if (batMay && pay.SessionId is long sid) await TryStartAsync(tenantId, sid, ct);
        _log.LogInformation("Tiền rửa xe {Ma} của chủ đầu tư {TenantId}: {SoTien} → {KetQua}", ma, tenantId, pay.SoTien, pay.KetQua);
        return pay.KetQua;
    }

    /// <summary>Khớp giao dịch với lượt rửa; trả true khi lượt đang chờ tiền và nên bật máy ngay.</summary>
    private static async Task<bool> MatchAsync(AppDbContext db, CarWashSetting setting, CarWashPayment pay, BankTxInput input, DateTime now, CancellationToken ct)
    {
        var nhan = Account(setting.BankAccountNo);
        if (nhan.Length == 0 || (Account(input.SoTaiKhoan) != nhan && Account(input.TaiKhoanPhu) != nhan))
        {
            pay.KetQua = CarWashPaymentResult.KhacTaiKhoan;
            pay.NoiDung = null;
            pay.GhiChu = "Không phải tài khoản nhận tiền rửa xe, hoặc là tin gửi thử của SePay.";
            return false;
        }

        if (CarWashPaymentRules.ExtractSessionCode(input.NoiDung) is not { } code)
        {
            if (MoneyWalletRules.ExtractCode(input.NoiDung) is { } maNap
                && await db.MoneyTopUps.FirstOrDefaultAsync(t => t.TenantId == setting.TenantId && t.Ma == maNap, ct) is { } nap)
            {
                pay.KetQua = CarWashPaymentResult.NapVi;
                pay.NoiDung = maNap; // không giữ tên người chuyển
                if (MoneyWallet.AddBankTopUp(db, nap, pay.SoTien, pay.MaGiaoDich, now) == null)
                    pay.GhiChu = "Chủ trạm đã xác nhận lần nạp này trước khi tiền báo về.";
                else
                    ZaloNotify.Customer(db, setting.TenantId, nap.CustomerId, ZaloKinds.ViTien,
                        ZaloText.MoneyToppedUp(pay.SoTien, await MoneyWallet.BalanceAsync(db, nap.CustomerId, setting.TenantId, ct) + pay.SoTien));
                return false;
            }
            pay.KetQua = CarWashPaymentResult.KhongCoMa;
            return false;
        }

        var s = await db.CarWashSessions.FirstOrDefaultAsync(x => x.TenantId == setting.TenantId && x.MaLuot == code, ct);
        if (s == null)
        {
            pay.KetQua = CarWashPaymentResult.KhongThayLuot;
            pay.GhiChu = $"Không có lượt {code}.";
            return false;
        }

        pay.SessionId = s.Id;
        if (s.NhanTienLuc != null)
        {
            pay.KetQua = CarWashPaymentResult.LuotKhongCho;
            pay.GhiChu = $"Lượt {code} đã trả tiền trước đó, khách chuyển trùng.";
            return false;
        }

        var choTien = s.TrangThai == CarWashSessionStatus.ChoThanhToan;
        // Nhân viên đã xác nhận chuyển khoản và bật máy trước khi tin của SePay tới.
        var daDuyetTay = s.HinhThucThanhToan is CarWashPaymentMethod.ChuyenKhoanQr or CarWashPaymentMethod.HonHopQr
            && s.TrangThai is not (CarWashSessionStatus.ChoThanhToan or CarWashSessionStatus.DaHuy);
        if (!choTien && !daDuyetTay)
        {
            pay.KetQua = CarWashPaymentResult.LuotKhongCho;
            pay.GhiChu = $"Tiền về khi lượt {code} ở trạng thái \"{CarWashRules.StatusLabel(s.TrangThai)}\". Hoàn tiền hoặc cho khách rửa lại.";
            return false;
        }
        if (pay.SoTien < s.SoTien)
        {
            pay.KetQua = CarWashPaymentResult.ThieuTien;
            pay.GhiChu = $"Lượt {code} cần {CarWashRules.FormatMoney(s.SoTien)}, khách chuyển {CarWashRules.FormatMoney(pay.SoTien)}.";
            if (choTien)
                s.LyDoLoi = $"Trạm mới nhận {CarWashRules.FormatMoney(pay.SoTien)}, còn thiếu {CarWashRules.FormatMoney(s.SoTien - pay.SoTien)}. Vui lòng báo nhân viên trạm.";
            return false;
        }

        pay.KetQua = CarWashPaymentResult.DaKhop;
        if (pay.SoTien > s.SoTien) pay.GhiChu = $"Khách chuyển dư {CarWashRules.FormatMoney(pay.SoTien - s.SoTien)}.";
        else if (daDuyetTay) pay.GhiChu = "Nhân viên đã bật máy trước khi tiền báo về.";
        s.NhanTienLuc = now;
        if (choTien) s.LyDoLoi = null;
        return choTien;
    }

    private async Task TryStartAsync(int tenantId, long sessionId, CancellationToken ct)
    {
        string? loi;
        try
        {
            var r = await _wash.ApprovePaymentRequestAsync(tenantId, sessionId, NguoiXacNhan, ct: ct);
            if (r.Ok) return;
            loi = r.Error;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Tiền đã ghi nhận xong: không để lỗi bật máy làm SePay tưởng tin chưa nhận.
            _log.LogError(ex, "Không bật được máy cho lượt {SessionId} đã nhận tiền.", sessionId);
            loi = "Chưa bật được máy.";
        }

        await using var db = _dbf.Create();
        var s = await db.CarWashSessions.FirstOrDefaultAsync(x => x.Id == sessionId, ct);
        if (s is not { TrangThai: CarWashSessionStatus.ChoThanhToan }) return;
        s.LyDoLoi = Cut(loi, 300);
        await db.SaveChangesAsync(ct);
    }

    private static string Account(string? s) =>
        new((s ?? "").Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private static string? Cut(string? s, int max) => s == null ? null : s.Length > max ? s[..max] : s;
}
