using TramHub.Core.Shared.Billing;
using TramHub.Core.Shared.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TramHub.Core.CarWash;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Iot;
using TramHub.Core.Shared.Text;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Core.Channels.Zalo;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Shared;
using TramHub.Infrastructure.Shared.Wallet;

namespace TramHub.Infrastructure.CarWash;

public sealed record CarWashStartResult(bool Ok, string? Error = null, string? MaLuot = null, long? SessionId = null)
{
    public static CarWashStartResult Success(string maLuot, long sessionId) => new(true, null, maLuot, sessionId);
    public static CarWashStartResult Fail(string error) => new(false, error);
}

public sealed record CarWashAckResult(bool Allow, string Cmd, string? Reason = null)
{
    public static CarWashAckResult Run() => new(true, "RUN");
    public static CarWashAckResult Stop(string? reason = null) => new(false, "STOP", reason);
}

public sealed record CarWashBayView(
    int Id,
    int StationId,
    string TenTram,
    string MaThietBi,
    string TenKhoang,
    string? MoTa,
    bool Online,
    bool DangBan,
    int ConLaiGiay,
    DateTime? LanCuoiOnline,
    CarWashMachines ThietBi = CarWashMachines.MayRua);

public sealed record CarWashSessionStatusDto(
    string MaLuot,
    string TrangThai,
    string NhanTrangThai,
    string HinhThucThanhToan,
    string TenKhoang,
    string TenGoi,
    int SoDiem,
    decimal SoTien,
    int ThoiLuongGiay,
    int ConLaiGiay,
    bool DaKetThuc,
    string? LyDoLoi,
    string? VietQrPayload = null,
    string? BankName = null,
    string? BankAccountNo = null,
    string? BankAccountName = null,
    string? TransferContent = null,
    string? MayDuocChon = null,
    CarWashMachines MayChoPhep = CarWashMachines.None,
    CarWashMachines MayDangChay = CarWashMachines.None,
    bool ChonTrenDienThoai = false,
    bool TuNhanTien = false,
    bool DaNhanTien = false,
    bool CoTheBatMay = false,
    IReadOnlyList<CarWashMachineTime>? GioTungMay = null,
    bool TraBangVi = false);

public sealed record CarWashCustomerPromoOverview(
    List<CarWashPromotion> ActivePromotions,
    List<CarWashStampProgress> StampProgress,
    Dictionary<int, CarWashPromoEvaluation> BestByPackage);

/// <summary>
/// Nghiệp vụ cốt lõi của module Rửa xe tự động IoT:
/// - Đổi 100% điểm (tự động Hold → Poll → ACK → Commit/Release)
/// - Thanh toán tiền mặt / VietQR / Hỗn hợp (Điểm + Tiền)
/// - Chương trình khuyến mãi (Tích lượt 5 tặng 1, Giờ vàng, Khách lần đầu, Combo Sạc+Rửa)
/// - Duyệt thu tiền bật máy 1 chạm, bật tại quầy, bật thử, dừng khẩn cấp, dọn phiên quá hạn.
/// </summary>
public sealed class CarWashService
{
    public static readonly TimeSpan UnpaidRequestTimeout = TimeSpan.FromMinutes(15);

    private readonly SystemDbFactory _dbf;
    private readonly IWalletService _wallet;
    private readonly IIotCarWashDispatcher _dispatcher;
    private readonly CarWashOptions _options;
    private readonly TimeProvider _clock;
    private readonly ILogger<CarWashService> _log;
    private readonly ICustomerChargingStats? _chargingStats;
    private readonly CarWashPollCache _poll;
    private readonly MoneyWallet _money;

    public CarWashService(
        SystemDbFactory dbf,
        IWalletService wallet,
        IIotCarWashDispatcher dispatcher,
        CarWashOptions options,
        TimeProvider clock,
        ILogger<CarWashService> log,
        ICustomerChargingStats? chargingStats = null,
        CarWashPollCache? pollCache = null,
        MoneyWallet? money = null)
    {
        _money = money ?? new MoneyWallet(dbf, clock);
        _dbf = dbf;
        _wallet = wallet;
        _dispatcher = dispatcher;
        _options = options;
        _clock = clock;
        _log = log;
        _chargingStats = chargingStats;
        _poll = pollCache ?? new CarWashPollCache();
    }

    private DateTime Now => _clock.GetLocalNow().DateTime;

    /// <summary>Lấy cấu hình thanh toán / VietQR của chủ đầu tư (trả giá trị mặc định nếu chưa lưu).</summary>
    public async Task<CarWashSetting> GetTenantSettingAsync(int tenantId, CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        return await db.CarWashSettings.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct)
            ?? new CarWashSetting { TenantId = tenantId, ChoPhepThanhToanHonHop = true, GiaTriMotDiemVnd = 1000 };
    }

    /// <summary>Tổng quan khuyến mãi đang áp dụng cho khách (tiến độ tích lượt 5 tặng 1 + mức giảm tốt nhất từng gói).</summary>
    public async Task<CarWashCustomerPromoOverview> GetCustomerPromoOverviewAsync(
        int tenantId,
        int? customerId,
        int? stationId,
        IReadOnlyList<CarWashPackage> packages,
        CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var now = Now;
        var promos = await LoadActivePromotionsAsync(db, tenantId, now, ct);
        var ctx = await BuildPromoContextAsync(db, tenantId, customerId, promos, now, ct);
        var stamps = CarWashPromoRules.GetStampProgressList(promos, stationId, ctx, now);

        var bestByPkg = new Dictionary<int, CarWashPromoEvaluation>();
        foreach (var pkg in packages)
        {
            var effStation = stationId ?? pkg.StationId ?? 0;
            bestByPkg[pkg.Id] = CarWashPromoRules.EvaluateBest(promos, pkg, effStation, ctx, now);
        }

        return new CarWashCustomerPromoOverview(promos, stamps, bestByPkg);
    }

    /// <summary>Khách hàng kích hoạt lượt rửa MIỄN PHÍ 100% khi đủ điều kiện khuyến mãi (VD: rửa 5 tặng 1).</summary>
    public async Task<CarWashStartResult> StartFreePromoAsync(
        int customerId,
        int tenantId,
        int bayId,
        int packageId,
        CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var now = Now;

        var (ok, err, bay, pkg) = await ValidateTenantBayPackageAsync(db, tenantId, bayId, packageId, now, ct);
        if (!ok || bay == null || pkg == null)
            return CarWashStartResult.Fail(err!);

        var promos = await LoadActivePromotionsAsync(db, tenantId, now, ct);
        var ctx = await BuildPromoContextAsync(db, tenantId, customerId, promos, now, ct);
        var eval = CarWashPromoRules.EvaluateBest(promos, pkg, bay.StationId, ctx, now);
        if (!eval.MienPhiHoanToan || eval.PromotionId == null)
            return CarWashStartResult.Fail("Bạn chưa đủ điều kiện hưởng lượt rửa miễn phí cho gói này.");

        await ExpireBayPendingSessionsAsync(db, bay.Id, now, ct);
        if (await IsBayBusyAsync(db, bay.Id, now, ct))
            return CarWashStartResult.Fail("Khoang rửa đang có xe sử dụng. Vui lòng chờ lượt hiện tại hoàn tất hoặc chọn khoang khác.");

        return await DispatchWithOptionalHoldAsync(
            db, tenantId, bay, pkg, customerId, CarWashPaymentMethod.KhuyenMaiMienPhi,
            soDiem: 0, soTien: 0m, giaTriMotDiemVnd: 0,
            nguoiKichHoat: "Khách hàng", nguoiXacNhanThanhToan: null, now, ct, eval);
    }

    /// <summary>Khách hàng kích hoạt rửa xe 100% bằng điểm (tự động áp dụng khuyến mãi tốt nhất nếu có).</summary>
    public async Task<CarWashStartResult> StartByCustomerAsync(
        int customerId,
        int tenantId,
        int bayId,
        int packageId,
        CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var now = Now;

        var (ok, err, bay, pkg) = await ValidateTenantBayPackageAsync(db, tenantId, bayId, packageId, now, ct);
        if (!ok || bay == null || pkg == null)
            return CarWashStartResult.Fail(err!);

        var promos = await LoadActivePromotionsAsync(db, tenantId, now, ct);
        var ctx = await BuildPromoContextAsync(db, tenantId, customerId, promos, now, ct);
        var eval = CarWashPromoRules.EvaluateBest(promos, pkg, bay.StationId, ctx, now);

        await ExpireBayPendingSessionsAsync(db, bay.Id, now, ct);
        if (await IsBayBusyAsync(db, bay.Id, now, ct))
            return CarWashStartResult.Fail("Khoang rửa đang có xe sử dụng. Vui lòng chờ lượt hiện tại hoàn tất hoặc chọn khoang khác.");

        // Nếu đủ điều kiện khuyến mãi miễn phí 100% → chạy miễn phí luôn, không trừ điểm!
        if (eval.MienPhiHoanToan && eval.PromotionId != null)
        {
            return await DispatchWithOptionalHoldAsync(
                db, tenantId, bay, pkg, customerId, CarWashPaymentMethod.KhuyenMaiMienPhi,
                soDiem: 0, soTien: 0m, giaTriMotDiemVnd: 0,
                nguoiKichHoat: "Khách hàng", nguoiXacNhanThanhToan: null, now, ct, eval);
        }

        int pointsRequired;
        int rateUsed = 0;
        var effPoints = eval.DiemSauGiam ?? pkg.SoDiem;
        var effMoney = eval.GiaSauGiam ?? pkg.GiaTien;

        if (effPoints is > 0)
        {
            pointsRequired = effPoints.Value;
        }
        else if (effMoney is > 0)
        {
            var setting = await GetSettingOnContextAsync(db, tenantId, ct);
            if (!setting.ChoPhepThanhToanHonHop || setting.GiaTriMotDiemVnd <= 0)
                return CarWashStartResult.Fail("Gói này chỉ nhận thanh toán bằng tiền.");
            var available = await _wallet.GetAvailableAsync(customerId, tenantId, ct);
            var mix = CarWashRules.CalculateMixedPayment(effMoney.Value, setting.GiaTriMotDiemVnd, available);
            if (mix.SoTienCanTra > 0 || mix.SoDiemDung <= 0)
                return CarWashStartResult.Fail($"Điểm hiện có chưa đủ để trả trọn gói ({CarWashRules.FormatMoney(effMoney.Value)}). Bạn có thể chọn thanh toán hỗn hợp.");
            pointsRequired = mix.SoDiemDung;
            rateUsed = setting.GiaTriMotDiemVnd;
        }
        else
        {
            return CarWashStartResult.Fail("Gói rửa xe chưa được cấu hình giá tiền hoặc số điểm.");
        }

        return await DispatchWithOptionalHoldAsync(
            db, tenantId, bay, pkg, customerId, CarWashPaymentMethod.Diem,
            pointsRequired, soTien: 0m, rateUsed,
            nguoiKichHoat: "Khách hàng", nguoiXacNhanThanhToan: null, now, ct, eval);
    }

    /// <summary>
    /// Rửa xe trừ tiền khách đã nạp trước (trọn gói, sau khuyến mãi) → bật máy ngay. Khách tự bấm khi đã đăng nhập, hoặc nhân viên bấm
    /// sau khi khách đọc đúng mã OTP — CẤM gọi với khách xác định bằng SĐT nhân viên tự gõ.
    /// </summary>
    public async Task<CarWashStartResult> StartByMoneyWalletAsync(
        int customerId, int tenantId, int bayId, int packageId, string nguoiKichHoat = "Khách hàng", string? ghiChuKhach = null, CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var now = Now;
        var (ok, err, bay, pkg) = await ValidateTenantBayPackageAsync(db, tenantId, bayId, packageId, now, ct);
        if (!ok || bay == null || pkg == null) return CarWashStartResult.Fail(err!);

        var promos = await LoadActivePromotionsAsync(db, tenantId, now, ct);
        var eval = CarWashPromoRules.EvaluateBest(promos, pkg, bay.StationId, await BuildPromoContextAsync(db, tenantId, customerId, promos, now, ct), now);
        await ExpireBayPendingSessionsAsync(db, bay.Id, now, ct);
        if (await IsBayBusyAsync(db, bay.Id, now, ct))
            return CarWashStartResult.Fail("Khoang rửa đang có xe sử dụng. Vui lòng chờ lượt hiện tại hoàn tất hoặc chọn khoang khác.");

        if (eval.MienPhiHoanToan && eval.PromotionId != null)
            return await DispatchWithOptionalHoldAsync(db, tenantId, bay, pkg, customerId, CarWashPaymentMethod.KhuyenMaiMienPhi, 0, 0m, 0,
                nguoiKichHoat, null, now, ct, eval, ghiChuKhach: ghiChuKhach);

        if ((eval.GiaSauGiam ?? pkg.GiaTien) is not > 0) return CarWashStartResult.Fail("Gói này chưa có giá tiền nên không trả bằng ví tiền được.");
        return await DispatchWithOptionalHoldAsync(db, tenantId, bay, pkg, customerId, CarWashPaymentMethod.ViTien, 0, (eval.GiaSauGiam ?? pkg.GiaTien)!.Value, 0,
            nguoiKichHoat, null, now, ct, eval, ghiChuKhach: ghiChuKhach);
    }

    /// <summary>Trả lại tiền ví của lượt không chạy trọn (gọi lặp an toàn; bỏ sót thì <see cref="CleanupExpiredAsync"/> trả sau).</summary>
    private async Task GiveMoneyBackAsync(CarWashSession s, CancellationToken ct)
    {
        if (s.MoneyHoldId is not long id) return;
        var r = await _money.GiveBackAsync(id, $"{s.TenGoi}: {s.LyDoLoi ?? CarWashRules.StatusLabel(s.TrangThai)}", ct);
        if (!r.Ok) _log.LogWarning("Chưa trả lại được tiền ví của lượt {MaLuot}: {Loi}", s.MaLuot, r.Error);
    }

    /// <summary>
    /// Khách hàng tạo yêu cầu rửa xe trả bằng Tiền (VietQR / Tiền mặt) hoặc Hỗn hợp (Điểm + Tiền).
    /// Tự động áp dụng khuyến mãi tốt nhất (nếu miễn phí 100% hoặc điểm đủ trả 100% sau giảm thì bật máy ngay).
    /// </summary>
    public async Task<CarWashStartResult> CreatePaymentRequestAsync(
        int? customerId,
        int tenantId,
        int bayId,
        int packageId,
        bool dungDiemHonHop,
        int? soDiemMuonDung,
        bool dungChuyenKhoanQr,
        CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var now = Now;

        var (ok, err, bay, pkg) = await ValidateTenantBayPackageAsync(db, tenantId, bayId, packageId, now, ct);
        if (!ok || bay == null || pkg == null)
            return CarWashStartResult.Fail(err!);

        if (pkg.GiaTien is not > 0)
            return CarWashStartResult.Fail("Gói này không cấu hình giá tiền — vui lòng chọn thanh toán bằng điểm.");

        await ExpireBayPendingSessionsAsync(db, bay.Id, now, ct);
        if (await IsBayBusyAsync(db, bay.Id, now, ct))
            return CarWashStartResult.Fail("Khoang rửa đang có xe sử dụng. Vui lòng chờ lượt hiện tại hoàn tất hoặc chọn khoang khác.");

        var promos = await LoadActivePromotionsAsync(db, tenantId, now, ct);
        var ctx = await BuildPromoContextAsync(db, tenantId, customerId, promos, now, ct);
        var eval = CarWashPromoRules.EvaluateBest(promos, pkg, bay.StationId, ctx, now);

        // Khuyến mãi miễn phí 100% → kích hoạt máy ngay lập tức, không cần QR hay duyệt tiền!
        if (eval.MienPhiHoanToan && eval.PromotionId != null)
        {
            return await DispatchWithOptionalHoldAsync(
                db, tenantId, bay, pkg, customerId, CarWashPaymentMethod.KhuyenMaiMienPhi,
                soDiem: 0, soTien: 0m, giaTriMotDiemVnd: 0,
                nguoiKichHoat: "Khách hàng", nguoiXacNhanThanhToan: null, now, ct, eval);
        }

        var setting = await GetSettingOnContextAsync(db, tenantId, ct);
        var giaCanTra = eval.GiaSauGiam ?? pkg.GiaTien.Value;
        var pointsUsed = 0;
        var cashNeeded = giaCanTra;
        var rateUsed = 0;

        if (dungDiemHonHop)
        {
            if (customerId == null)
                return CarWashStartResult.Fail("Vui lòng đăng nhập để dùng điểm kết hợp thanh toán.");
            if (!setting.ChoPhepThanhToanHonHop || setting.GiaTriMotDiemVnd <= 0)
                return CarWashStartResult.Fail("Trạm chưa bật thanh toán hỗn hợp điểm + tiền.");

            var available = await _wallet.GetAvailableAsync(customerId.Value, tenantId, ct);
            var mix = CarWashRules.CalculateMixedPayment(giaCanTra, setting.GiaTriMotDiemVnd, available, soDiemMuonDung);
            pointsUsed = mix.SoDiemDung;
            cashNeeded = mix.SoTienCanTra;
            rateUsed = pointsUsed > 0 ? setting.GiaTriMotDiemVnd : 0;

            if (cashNeeded == 0 && pointsUsed > 0)
            {
                return await DispatchWithOptionalHoldAsync(
                    db, tenantId, bay, pkg, customerId, CarWashPaymentMethod.Diem,
                    pointsUsed, soTien: 0m, rateUsed,
                    nguoiKichHoat: "Khách hàng", nguoiXacNhanThanhToan: null, now, ct, eval);
            }
        }

        var method = pointsUsed > 0
            ? (dungChuyenKhoanQr ? CarWashPaymentMethod.HonHopQr : CarWashPaymentMethod.HonHopTienMat)
            : (dungChuyenKhoanQr ? CarWashPaymentMethod.ChuyenKhoanQr : CarWashPaymentMethod.TienMat);

        var maLuot = CarWashRules.NewSessionCode(now);
        var chiPhiDien = CarWashRules.CalculateElectricityCost(pkg.DienDuKienKwh, setting.DonGiaDienVnd);
        var session = new CarWashSession
        {
            TenantId = tenantId,
            StationId = bay.StationId,
            BayId = bay.Id,
            PackageId = pkg.Id,
            CustomerId = customerId,
            MaLuot = maLuot,
            TenGoi = pkg.TenGoi,
            HinhThucThanhToan = method,
            SoDiem = pointsUsed,
            SoTien = cashNeeded,
            GiaTriMotDiemVnd = rateUsed,
            DienDuKienKwh = pkg.DienDuKienKwh,
            DonGiaDienVnd = setting.DonGiaDienVnd,
            ChiPhiDienVnd = chiPhiDien,
            ChiPhiVatTuVnd = pkg.ChiPhiVatTuVnd,
            PromotionId = eval.PromotionId,
            TenKhuyenMai = eval.TenKhuyenMai != null ? Cut(eval.TenKhuyenMai, 120) : null,
            SoTienGiam = eval.SoTienGiam,
            SoDiemGiam = eval.SoDiemGiam,
            ThoiLuongGiay = pkg.ThoiLuongGiay,
            ThietBi = CarWashMachineRules.ChoLuot(bay.ThietBi, pkg.ThietBi),
            TheoTungMay = pkg.TheoTungMay,
            GiayXitNuoc = pkg.GiayXitNuoc,
            GiayBotTuyet = pkg.GiayBotTuyet,
            GiayHutBui = pkg.GiayHutBui,
            TrangThai = CarWashSessionStatus.ChoThanhToan,
            TaoLuc = now,
            HetHanLenhLuc = now.Add(UnpaidRequestTimeout),
            HetHanGiuDiemLuc = now.Add(UnpaidRequestTimeout),
            NguoiKichHoat = "Khách hàng",
        };
        db.CarWashSessions.Add(session);
        await db.SaveChangesAsync(ct);

        return CarWashStartResult.Success(maLuot, session.Id);
    }

    /// <summary>
    /// Nhân viên / Chủ trạm duyệt yêu cầu <see cref="CarWashSessionStatus.ChoThanhToan"/> (đã nhận tiền mặt / VietQR) →
    /// tạm giữ phần điểm hỗn hợp (nếu có) → đẩy lệnh START xuống ESP32. Lượt đã nhận tiền qua SePay mà máy chưa chạy
    /// (khoang bận, mất mạng) được bật lại bằng chính hàm này — khách không phải trả tiền lần hai.
    /// </summary>
    public async Task<CarWashStartResult> ApprovePaymentRequestAsync(
        int tenantId,
        long sessionId,
        string nguoiXacNhan,
        CarWashPaymentMethod? overrideCashType = null,
        CancellationToken ct = default,
        string? nguoiThuId = null)
    {
        await using var db = _dbf.Create();
        var now = Now;

        var session = await db.CarWashSessions
            .Include(s => s.Bay).ThenInclude(b => b!.Station)
            .FirstOrDefaultAsync(s => s.Id == sessionId && s.TenantId == tenantId, ct);
        if (session == null)
            return CarWashStartResult.Fail("Không tìm thấy yêu cầu thanh toán.");
        if (session.TrangThai != CarWashSessionStatus.ChoThanhToan && !CarWashPaymentRules.CoTheBatMay(session, now))
            return CarWashStartResult.Fail($"Yêu cầu này hiện ở trạng thái \"{CarWashRules.StatusLabel(session.TrangThai)}\", không thể duyệt.");

        var bay = session.Bay;
        if (bay == null || !bay.DangHoatDong || bay.Station is not { DangHoatDong: true })
            return CarWashStartResult.Fail("Khoang rửa đang tạm ngưng hoạt động.");
        if (!_poll.IsOnline(bay, now, _options.DeviceOnlineThreshold))
            return CarWashStartResult.Fail("Máy tại khoang này đang ngoại tuyến (mất mạng hoặc mất điện). Thử lại sau ít phút hoặc báo nhân viên trạm.");
        if (CarWashMachineRules.KiemTra(bay, session.ThietBi, session) is string thieuMay)
            return CarWashStartResult.Fail(thieuMay);

        await ExpireBayPendingSessionsAsync(db, bay.Id, now, ct);
        if (await IsBayBusyAsync(db, bay.Id, now, ct))
            return CarWashStartResult.Fail("Khoang rửa đang bận lượt khác. Vui lòng chờ lượt hiện tại xong rồi bấm duyệt lại.");

        long? holdId = null;
        if (session.SoDiem > 0)
        {
            if (session.CustomerId == null)
                return CarWashStartResult.Fail("Yêu cầu hỗn hợp thiếu thông tin khách hàng để trừ điểm.");
            var ghiChu = $"Rửa xe hỗn hợp: {session.TenGoi} – {bay.TenKhoang} (+{CarWashRules.FormatMoney(session.SoTien)})";
            // Lần bật trước không thành thì tạm giữ cũ đã trả điểm và không dùng lại được → mã tham chiếu mới cho lần này.
            var daKetThuc = await db.PointHolds.AsNoTracking().CountAsync(h => h.SourceModule == SourceModule.CarWash
                && (h.ReferenceId == session.MaLuot || h.ReferenceId.StartsWith(session.MaLuot + "-L"))
                && (h.TrangThai == HoldStatus.DaTra || h.TrangThai == HoldStatus.HetHan
                    || (h.TrangThai == HoldStatus.DangGiu && h.HetHanLuc <= now)), ct);
            var hold = await _wallet.HoldAsync(
                session.CustomerId.Value, tenantId, session.SoDiem, SourceModule.CarWash,
                daKetThuc == 0 ? session.MaLuot : $"{session.MaLuot}-L{daKetThuc + 1}", _options.HoldTimeout, ghiChu, ct);
            if (!hold.Ok || hold.Id == null)
                return CarWashStartResult.Fail($"Không thể tạm giữ {session.SoDiem:N0} điểm của khách: {hold.Error}");
            holdId = hold.Id.Value;
        }

        if (overrideCashType != null)
        {
            session.HinhThucThanhToan = session.SoDiem > 0
                ? (overrideCashType == CarWashPaymentMethod.TienMat ? CarWashPaymentMethod.HonHopTienMat : CarWashPaymentMethod.HonHopQr)
                : (overrideCashType == CarWashPaymentMethod.TienMat ? CarWashPaymentMethod.TienMat : CarWashPaymentMethod.ChuyenKhoanQr);
        }

        var hetHanLenh = now.Add(_options.CommandTtl);
        var hetHanGiu = now.Add(_options.HoldTimeout);
        session.PointHoldId = holdId;
        session.TrangThai = CarWashSessionStatus.ChoThietBi;
        session.HetHanLenhLuc = hetHanLenh;
        session.HetHanGiuDiemLuc = hetHanGiu;
        session.NguoiXacNhanThanhToan = Cut(nguoiXacNhan, 100);
        session.NguoiThuId = nguoiThuId;
        session.XacNhanThanhToanLuc = now;
        session.KetThucLuc = null;
        session.LyDoLoi = null;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            _log.LogWarning(ex, "Xung đột khi duyệt yêu cầu rửa {SessionId} trên khoang {BayId}.", session.Id, bay.Id);
            if (holdId != null)
                await _wallet.ReleaseAsync(holdId.Value, "Khoang rửa vừa có lượt khác kích hoạt", ct);
            return CarWashStartResult.Fail("Khoang rửa vừa có lượt khác kích hoạt. Vui lòng thử lại sau.");
        }

        var dispatch = await _dispatcher.DispatchStartAsync(
            new IotWashStartCommand(bay.MaThietBi, session.MaLuot, session.ThoiLuongGiay, hetHanLenh), ct);
        if (!dispatch.Ok)
        {
            session.TrangThai = CarWashSessionStatus.ThatBai;
            session.KetThucLuc = Now;
            session.LyDoLoi = Cut(dispatch.Error ?? "Không gửi được lệnh tới thiết bị", 300);
            await db.SaveChangesAsync(ct);
            if (holdId != null)
                await _wallet.ReleaseAsync(holdId.Value, session.LyDoLoi, ct);
            return CarWashStartResult.Fail(session.LyDoLoi);
        }

        return CarWashStartResult.Success(session.MaLuot, session.Id);
    }

    /// <summary>Khách bấm "Bật máy" cho lượt đã nhận tiền qua SePay nhưng máy chưa chạy được.</summary>
    public async Task<CarWashStartResult> StartPaidByCustomerAsync(int tenantId, int? customerId, string maLuot, CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var ma = (maLuot ?? "").Trim();
        var s = await db.CarWashSessions.AsNoTracking().FirstOrDefaultAsync(x => x.TenantId == tenantId && x.MaLuot == ma, ct);
        if (s == null || (s.CustomerId != null && s.CustomerId != customerId))
            return CarWashStartResult.Fail("Không tìm thấy lượt rửa.");
        if (!CarWashPaymentRules.CoTheBatMay(s, Now))
            return CarWashStartResult.Fail("Lượt này không bật máy được nữa. Vui lòng báo nhân viên trạm.");
        return await ApprovePaymentRequestAsync(tenantId, s.Id, "SePay (khách bật máy)", ct: ct);
    }

    /// <summary>Hủy yêu cầu đang chờ thanh toán (trước khi duyệt bật máy).</summary>
    public async Task<(bool Ok, string Message)> CancelPaymentRequestAsync(
        int tenantId,
        long sessionId,
        string nguoiHuy,
        string? lyDo = null,
        CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var session = await db.CarWashSessions.FirstOrDefaultAsync(s => s.Id == sessionId && s.TenantId == tenantId, ct);
        if (session == null) return (false, "Không tìm thấy yêu cầu.");
        if (session.TrangThai != CarWashSessionStatus.ChoThanhToan)
            return (false, "Chỉ hủy được yêu cầu đang chờ thanh toán.");
        if (session.NhanTienLuc != null && string.IsNullOrWhiteSpace(lyDo))
            lyDo = $"Đã nhận tiền nhưng bị hủy bởi {nguoiHuy}. Liên hệ trạm để được hoàn tiền.";

        session.TrangThai = CarWashSessionStatus.DaHuy;
        session.KetThucLuc = Now;
        session.LyDoLoi = Cut(string.IsNullOrWhiteSpace(lyDo) ? $"Đã hủy bởi {nguoiHuy}" : lyDo.Trim(), 300);
        await db.SaveChangesAsync(ct);
        return (true, $"Đã hủy yêu cầu {session.MaLuot}.");
    }

    /// <summary>
    /// Nhân viên / Chủ trạm thu tiền trực tiếp tại quầy (tiền mặt / chuyển khoản, khách không cần tài khoản) và bật máy ngay.
    /// <paramref name="customerPhone"/> (nhân viên gõ) CHỈ để ghi lượt rửa cho khách. Trừ điểm bắt buộc có
    /// <paramref name="khachDaXacMinhId"/> = khách vừa đọc đúng mã OTP — giống bán hàng tại quầy.
    /// </summary>
    public async Task<CarWashStartResult> StartPaidAtCounterAsync(
        int tenantId,
        int bayId,
        int packageId,
        bool laChuyenKhoan,
        string? customerPhone,
        bool dungDiemHonHop,
        string nguoiThu,
        CancellationToken ct = default,
        int? khachDaXacMinhId = null,
        string? nguoiThuId = null,
        string? ghiChuKhach = null)
    {
        await using var db = _dbf.Create();
        var now = Now;

        var (ok, err, bay, pkg) = await ValidateTenantBayPackageAsync(db, tenantId, bayId, packageId, now, ct);
        if (!ok || bay == null || pkg == null)
            return CarWashStartResult.Fail(err!);

        if (pkg.GiaTien is not > 0)
            return CarWashStartResult.Fail("Gói rửa này chưa đặt giá tiền (VNĐ).");

        await ExpireBayPendingSessionsAsync(db, bay.Id, now, ct);
        if (await IsBayBusyAsync(db, bay.Id, now, ct))
            return CarWashStartResult.Fail("Khoang rửa đang bận.");

        int? customerId = null;
        int pointsUsed = 0;
        decimal cashCollected = pkg.GiaTien.Value;
        int rateUsed = 0;

        if (!string.IsNullOrWhiteSpace(customerPhone))
        {
            var normPhone = TextNormalizer.Phone(customerPhone);
            if (normPhone == null)
                return CarWashStartResult.Fail("Số điện thoại khách hàng không đúng định dạng 10 số.");
            var cust = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.SoDienThoai == normPhone, ct);
            if (cust is { DangHoatDong: false })
                return CarWashStartResult.Fail("Tài khoản khách đang bị khóa.");
            customerId = cust?.Id;

            if (dungDiemHonHop)
            {
                if (cust == null || khachDaXacMinhId != cust.Id)
                    return CarWashStartResult.Fail("Muốn trừ điểm, khách cần đọc mã OTP nhận qua Zalo.");
                var setting = await GetSettingOnContextAsync(db, tenantId, ct);
                if (!setting.ChoPhepThanhToanHonHop || setting.GiaTriMotDiemVnd <= 0)
                    return CarWashStartResult.Fail("Trạm chưa bật cấu hình thanh toán hỗn hợp.");
                var available = await _wallet.GetAvailableAsync(cust.Id, tenantId, ct);
                var mix = CarWashRules.CalculateMixedPayment(pkg.GiaTien.Value, setting.GiaTriMotDiemVnd, available);
                pointsUsed = mix.SoDiemDung;
                cashCollected = mix.SoTienCanTra;
                rateUsed = pointsUsed > 0 ? setting.GiaTriMotDiemVnd : 0;
            }
        }
        else if (dungDiemHonHop)
        {
            return CarWashStartResult.Fail("Vui lòng nhập SĐT khách hàng để trừ điểm hỗn hợp.");
        }
        // Số chưa có tài khoản: mở luôn để khách (không cần xe điện) có lịch sử rửa và khuyến mãi tích lượt.
        if (customerId == null && !string.IsNullOrWhiteSpace(customerPhone))
            customerId = (await CustomerSignup.CreateAsync(db, customerPhone, null, tenantId, ct)).Customer?.Id;

        var method = pointsUsed > 0
            ? (cashCollected == 0
                ? CarWashPaymentMethod.Diem
                : (laChuyenKhoan ? CarWashPaymentMethod.HonHopQr : CarWashPaymentMethod.HonHopTienMat))
            : (laChuyenKhoan ? CarWashPaymentMethod.ChuyenKhoanQr : CarWashPaymentMethod.TienMat);

        return await DispatchWithOptionalHoldAsync(
            db, tenantId, bay, pkg, customerId, method,
            pointsUsed, cashCollected, rateUsed,
            nguoiKichHoat: nguoiThu, nguoiXacNhanThanhToan: nguoiThu, now, ct, nguoiThuId: nguoiThuId, ghiChuKhach: ghiChuKhach);
    }

    /// <summary>Chủ trạm / nhân viên bật thử không thu tiền và không trừ điểm khách (SoDiem = 0, SoTien = 0).</summary>
    public async Task<CarWashStartResult> StartManualAsync(
        int tenantId,
        int bayId,
        int durationSec,
        string tenGoi,
        string nguoiKichHoat,
        CancellationToken ct = default,
        bool gioiHanSoLan = false)
    {
        if (durationSec is < CarWashTestRules.GiayToiThieu or > CarWashTestRules.GiayToiDa)
            return CarWashStartResult.Fail($"Mỗi lần bật thử chỉ từ {CarWashTestRules.GiayToiThieu} đến {CarWashTestRules.GiayToiDa} giây.");

        await using var db = _dbf.Create();
        var now = Now;

        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        if (tenant is not { DangHoatDong: true } || !TenantModules.IsEnabled(tenant, SourceModule.CarWash))
            return CarWashStartResult.Fail(TenantModules.DisabledMessage(SourceModule.CarWash));

        var bay = await db.CarWashBays.Include(b => b.Station)
            .FirstOrDefaultAsync(b => b.Id == bayId && b.TenantId == tenantId, ct);
        if (bay == null || !bay.DangHoatDong || bay.Station is not { DangHoatDong: true })
            return CarWashStartResult.Fail("Khoang rửa không tồn tại hoặc đang tạm ngưng.");

        if (!_poll.IsOnline(bay, now, _options.DeviceOnlineThreshold))
            return CarWashStartResult.Fail("Thiết bị tại khoang này đang ngoại tuyến. Vui lòng kiểm tra nguồn và mạng của ESP32.");
        if (CarWashMachineRules.KiemTra(bay, bay.ThietBi) is string loiMay)
            return CarWashStartResult.Fail(loiMay);

        await ExpireBayPendingSessionsAsync(db, bay.Id, now, ct);
        if (await IsBayBusyAsync(db, bay.Id, now, ct))
            return CarWashStartResult.Fail("Khoang rửa đang bận.");

        if (gioiHanSoLan)
        {
            var homNay = now.Date;
            // Chỉ đếm lần máy đã chạy thật; lần mất mạng / không phản hồi không tính.
            var daThu = await db.CarWashSessions.CountAsync(s => s.BayId == bay.Id && s.HinhThucThanhToan == CarWashPaymentMethod.BatThu
                                                                 && s.BatDauLuc != null && s.TaoLuc >= homNay, ct);
            if (daThu >= CarWashTestRules.SoLanMoiNgay)
                return CarWashStartResult.Fail($"Khoang này đã bật thử {daThu} lần hôm nay. Nhờ chủ trạm bật thử tiếp, hoặc bấm \"Thu tiền & Bật\" nếu rửa xe cho khách.");
            // Báo một lần khi dùng tới lượt cuối trong ngày để chủ trạm biết khoang bị thử nhiều bất thường.
            if (daThu == CarWashTestRules.SoLanMoiNgay - 1)
                ZaloNotify.Owners(db, tenantId, ZaloKinds.TienRuaXe,
                    $"⚠️ {bay.TenKhoang} ({bay.Station.TenTram}) đã bật thử {CarWashTestRules.SoLanMoiNgay} lần hôm nay, lần cuối bởi {nguoiKichHoat}. Bật thử không thu tiền — xem ở Rửa xe → Lịch sử lượt rửa.");
        }

        var maLuot = CarWashRules.NewSessionCode(now);
        var hetHanLenh = now.Add(_options.CommandTtl);
        var hetHanGiu = now.Add(_options.HoldTimeout);
        var session = new CarWashSession
        {
            TenantId = tenantId,
            StationId = bay.StationId,
            BayId = bay.Id,
            MaLuot = maLuot,
            TenGoi = string.IsNullOrWhiteSpace(tenGoi) ? $"Bật thử ({CarWashRules.FormatDuration(durationSec)})" : Cut(tenGoi.Trim(), 100),
            HinhThucThanhToan = CarWashPaymentMethod.BatThu,
            SoDiem = 0,
            SoTien = 0,
            ThoiLuongGiay = durationSec,
            ThietBi = bay.ThietBi,
            TrangThai = CarWashSessionStatus.ChoThietBi,
            TaoLuc = now,
            HetHanLenhLuc = hetHanLenh,
            HetHanGiuDiemLuc = hetHanGiu,
            NguoiKichHoat = Cut(nguoiKichHoat, 100),
        };

        try
        {
            db.CarWashSessions.Add(session);
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return CarWashStartResult.Fail("Khoang rửa vừa có lượt khác kích hoạt.");
        }

        var dispatch = await _dispatcher.DispatchStartAsync(new IotWashStartCommand(bay.MaThietBi, maLuot, durationSec, hetHanLenh), ct);
        if (!dispatch.Ok)
        {
            session.TrangThai = CarWashSessionStatus.ThatBai;
            session.KetThucLuc = Now;
            session.LyDoLoi = Cut(dispatch.Error ?? "Không gửi được lệnh tới thiết bị", 300);
            await db.SaveChangesAsync(ct);
            return CarWashStartResult.Fail(session.LyDoLoi);
        }

        return CarWashStartResult.Success(maLuot, session.Id);
    }

    /// <summary>Dừng khẩn cấp khoang đang rửa (hoặc hủy lệnh đang chờ thiết bị).</summary>
    public async Task<(bool Ok, string Message)> RequestEmergencyStopAsync(
        int tenantId,
        int bayId,
        string nguoiThucHien,
        string? lyDo = null,
        CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var now = Now;
        var bay = await db.CarWashBays.FirstOrDefaultAsync(b => b.Id == bayId && b.TenantId == tenantId, ct);
        if (bay == null) return (false, "Không tìm thấy khoang rửa.");

        var active = await db.CarWashSessions
            .Where(s => s.BayId == bayId && (s.TrangThai == CarWashSessionStatus.DangRua || s.TrangThai == CarWashSessionStatus.ChoThietBi))
            .OrderByDescending(s => s.Id)
            .FirstOrDefaultAsync(ct);
        if (active == null) return (false, "Khoang này hiện không có lượt rửa nào đang chạy.");

        var note = Cut(string.IsNullOrWhiteSpace(lyDo) ? $"Dừng khẩn cấp bởi {nguoiThucHien}" : $"{lyDo.Trim()} ({nguoiThucHien})", 300);

        if (active.TrangThai == CarWashSessionStatus.ChoThietBi)
        {
            active.TrangThai = CarWashSessionStatus.DaHuy;
            active.KetThucLuc = now;
            active.LyDoLoi = note;
            await db.SaveChangesAsync(ct);
            if (active.PointHoldId is long holdId)
                await _wallet.ReleaseAsync(holdId, note, ct);
            await GiveMoneyBackAsync(active, ct);
            return (true, "Đã hủy lệnh đang chờ và trả lại điểm, tiền tạm giữ.");
        }

        active.YeuCauDung = true;
        active.LyDoLoi = note;
        await db.SaveChangesAsync(ct);
        await _dispatcher.DispatchStopAsync(new IotWashStopCommand(bay.MaThietBi, active.MaLuot), ct);
        return (true, "Đã gửi lệnh dừng khẩn cấp tới thiết bị (máy sẽ ngắt ở nhịp kết nối kế tiếp).");
    }

    /// <summary>Xác thực thiết bị ESP32 qua X-Device-Id và X-Device-Key (so sánh băm SHA-256).</summary>
    public async Task<CarWashBay?> AuthenticateDeviceAsync(string? deviceId, string? deviceKey, CancellationToken ct = default)
    {
        var code = CarWashRules.NormalizeDeviceCode(deviceId);
        if (code == null || string.IsNullOrWhiteSpace(deviceKey)) return null;

        // Khoang đã xác thực gần đây và chưa đổi (khoang / trạm / chủ đầu tư) thì không hỏi CSDL; khóa vẫn kiểm lại.
        var now = Now;
        if (_poll.CachedBay(code, now) is { } cached)
            return CarWashRules.VerifyDeviceSecret(deviceKey, cached.DeviceSecretHash) ? cached : null;

        await using var db = _dbf.Create();
        var idOnly = await db.CarWashBays.AsNoTracking().Where(b => b.MaThietBi == code).Select(b => (int?)b.Id).FirstOrDefaultAsync(ct);
        if (idOnly == null) return null;
        var version = CarWashPollSignal.Version(idOnly.Value);

        var bay = await db.CarWashBays.AsNoTracking()
            .Include(b => b.Station)
            .FirstOrDefaultAsync(b => b.Id == idOnly.Value, ct);
        if (bay == null || !bay.DangHoatDong || bay.Station is not { DangHoatDong: true }) return null;

        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == bay.TenantId, ct);
        if (tenant is not { DangHoatDong: true } || !TenantModules.IsEnabled(tenant, SourceModule.CarWash)) return null;

        if (!CarWashRules.VerifyDeviceSecret(deviceKey, bay.DeviceSecretHash)) return null;
        _poll.RememberBay(code, bay, version, now);
        return bay;
    }

    /// <summary>
    /// ESP32 gọi GET /api/v1/iot/poll: ghi nhận heartbeat, dọn lệnh hết hạn của khoang và trả lệnh tiếp theo.
    /// Đường nhanh: khoang vừa biết "không có lệnh" (và tủ không báo đang rửa) thì trả lời từ bộ nhớ, không hỏi CSDL;
    /// "lần cuối trực tuyến" chỉ ghi CSDL mỗi <see cref="CarWashOptions.HeartbeatPersist"/> (xem <see cref="CarWashPollCache"/>).
    /// </summary>
    public async Task<IotPollResponse> HandlePollAsync(
        int bayId,
        string maThietBi,
        string? ip,
        string? firmware,
        CancellationToken ct = default,
        string? luotDangChay = null,
        int mayDangChay = 0,
        string? daDungGiay = null,
        string? loiCapNhat = null)
    {
        var now = Now;
        ip = string.IsNullOrWhiteSpace(ip) ? null : Cut(ip.Trim(), 45);
        firmware = string.IsNullOrWhiteSpace(firmware) ? null : Cut(firmware.Trim(), 32);
        loiCapNhat = CarWashFirmwareRules.CleanError(loiCapNhat);
        var persist = _poll.Seen(bayId, now, ip, firmware, _options.HeartbeatPersist) || loiCapNhat != null;

        if (string.IsNullOrWhiteSpace(luotDangChay) && _poll.IdlePollMs(bayId, now) is int idleMs)
        {
            if (persist) await PersistHeartbeatAsync(bayId, now, ip, firmware, loiCapNhat, ct);
            return IotPollResponse.Idle(idleMs);
        }

        var version = CarWashPollSignal.Version(bayId); // đọc TRƯỚC khi hỏi CSDL
        await using var db = _dbf.Create();

        var bay = await db.CarWashBays.FirstOrDefaultAsync(b => b.Id == bayId, ct);
        if (bay == null || !bay.DangHoatDong)
            return IotPollResponse.Idle(_options.EffectivePollIntervalMs);

        if (persist) ApplyHeartbeat(bay, now, ip, firmware, loiCapNhat);

        if (!string.IsNullOrWhiteSpace(luotDangChay))
        {
            var dangRua = await db.CarWashSessions.FirstOrDefaultAsync(
                s => s.BayId == bay.Id && s.MaLuot == luotDangChay && s.TrangThai == CarWashSessionStatus.DangRua, ct);
            var may = (CarWashMachines)mayDangChay;
            if (dangRua != null && CarWashMachineRules.ChonHopLe(dangRua.ThietBi, may)) dangRua.MayDangChay = may;
            if (dangRua != null && CarWashUsageRules.Parse(daDungGiay) is int[] daDung) CarWashUsageRules.Apply(dangRua, daDung);
        }

        await ExpireBayPendingSessionsAsync(db, bay.Id, now, ct);
        await db.SaveChangesAsync(ct);

        var res = await _dispatcher.PollNextAsync(maThietBi, ct);
        // Không có lệnh nào và tủ không đang rửa → các lượt hỏi sau trả lời từ bộ nhớ đến khi khoang đổi / hết hạn.
        if (res.Kind == IotPollCommandKind.Idle && res.SelectOutput == null && string.IsNullOrWhiteSpace(luotDangChay)
            && _options.IdleCache > TimeSpan.Zero)
            _poll.MarkIdle(bayId, version, now + _options.IdleCache, res.PollMs);
        else
            _poll.ForgetIdle(bayId);
        return res;
    }

    /// <summary>Ghi nhịp sống xuống CSDL (thưa — xem <see cref="CarWashPollCache.Seen"/>).</summary>
    private static void ApplyHeartbeat(CarWashBay bay, DateTime now, string? ip, string? firmware, string? loiCapNhat)
    {
        bay.LanCuoiOnline = now;
        if (ip != null) bay.IpGanNhat = ip;
        if (firmware != null && firmware != bay.FirmwareVersion)
        {
            bay.FirmwareVersion = firmware;
            bay.LoiCapNhat = null; // đã lên bản khác: lỗi cũ không còn đúng
        }
        if (loiCapNhat != null) bay.LoiCapNhat = loiCapNhat;
    }

    private async Task PersistHeartbeatAsync(int bayId, DateTime now, string? ip, string? firmware, string? loiCapNhat, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var bay = await db.CarWashBays.FirstOrDefaultAsync(b => b.Id == bayId, ct);
        if (bay == null) return;
        ApplyHeartbeat(bay, now, ip, firmware, loiCapNhat);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Khách chọn máy trên điện thoại (dự phòng cho nút tại khoang). Chỉ chủ lượt rửa, chỉ khi đang rửa,
    /// chỉ máy có trong gói; ESP32 nhận ở lần hỏi kế tiếp, quá hạn thì lệnh tự bỏ.
    /// </summary>
    public async Task<(bool Ok, string? Error)> SelectMachineAsync(
        int tenantId, int? customerId, string maLuot, CarWashMachines may, CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var now = Now;
        var session = await db.CarWashSessions.Include(s => s.Bay)
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.MaLuot == maLuot.Trim(), ct);
        if (session?.Bay == null || (session.CustomerId != null && session.CustomerId != customerId))
            return (false, "Không tìm thấy lượt rửa.");
        if (session.TrangThai != CarWashSessionStatus.DangRua || session.YeuCauDung
            || CarWashRules.RemainingWashSeconds(session, now) <= 0)
            return (false, "Lượt rửa đã kết thúc.");
        if (!CarWashMachineRules.ChonTrenDienThoai(session.Bay))
            return (false, "Khoang này chỉ chọn máy bằng nút tại khoang.");
        if (!CarWashMachineRules.ChonHopLe(session.ThietBi, may))
            return (false, "Máy này không có trong gói bạn đã mua.");
        if (!_poll.IsOnline(session.Bay, now, _options.DeviceOnlineThreshold))
            return (false, "Khoang đang mất mạng. Hãy bấm nút tại khoang.");

        session.MayYeuCau = may;
        session.LenhChonMay++;
        session.ChonMayLuc = now;
        await db.SaveChangesAsync(ct);
        return (true, null);
    }

    /// <summary>ESP32 gọi POST /api/v1/iot/ack sau khi đóng relay (hoặc báo lỗi relay): Commit hoặc Release điểm.</summary>
    public async Task<CarWashAckResult> HandleAckAsync(
        int bayId,
        string? sessionCode,
        bool ok,
        string? reason,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sessionCode))
            return CarWashAckResult.Stop("Thiếu mã lượt rửa.");

        await using var db = _dbf.Create();
        var now = Now;
        var code = sessionCode.Trim();

        var bay = await db.CarWashBays.FirstOrDefaultAsync(b => b.Id == bayId, ct);
        if (bay == null) return CarWashAckResult.Stop("Không tìm thấy thiết bị.");
        bay.LanCuoiOnline = now;

        var session = await db.CarWashSessions.FirstOrDefaultAsync(s => s.BayId == bayId && s.MaLuot == code, ct);
        if (session == null)
        {
            await db.SaveChangesAsync(ct);
            return CarWashAckResult.Stop("Không tìm thấy lượt rửa tương ứng.");
        }

        if (session.TrangThai == CarWashSessionStatus.DangRua)
        {
            await db.SaveChangesAsync(ct);
            return session.YeuCauDung
                ? CarWashAckResult.Stop("Lượt rửa đã nhận lệnh dừng khẩn cấp.")
                : CarWashAckResult.Run();
        }

        if (session.YeuCauDung || session.TrangThai != CarWashSessionStatus.ChoThietBi)
        {
            await db.SaveChangesAsync(ct);
            if (session.TrangThai != CarWashSessionStatus.HoanThanh) await GiveMoneyBackAsync(session, ct);
            return CarWashAckResult.Stop("Lượt rửa đã hết hạn hoặc đã bị hủy.");
        }

        if (!ok)
        {
            var err = Cut(string.IsNullOrWhiteSpace(reason) ? "Thiết bị báo lỗi khi đóng điện." : reason.Trim(), 300);
            session.TrangThai = CarWashSessionStatus.ThatBai;
            session.KetThucLuc = now;
            session.LyDoLoi = err;
            bay.TrangThaiThietBi = CarWashDeviceState.Loi;
            await db.SaveChangesAsync(ct);

            if (session.PointHoldId is long holdId)
                await _wallet.ReleaseAsync(holdId, err, ct);
            await GiveMoneyBackAsync(session, ct);

            return CarWashAckResult.Stop(err);
        }

        if (session.PointHoldId != null || session.MoneyHoldId != null)
        {
            var commit = session.PointHoldId is long commitHoldId
                ? await _wallet.CommitAsync(commitHoldId, ct)
                : await _money.CommitAsync(session.MoneyHoldId!.Value, ct);
            if (!commit.Ok)
            {
                session.TrangThai = CarWashSessionStatus.QuaHan;
                session.KetThucLuc = now;
                session.LyDoLoi = Cut(commit.Error ?? "Quá hạn giữ điểm, đã yêu cầu máy ngắt điện.", 300);
                bay.TrangThaiThietBi = CarWashDeviceState.SanSang;
                await db.SaveChangesAsync(ct);
                await GiveMoneyBackAsync(session, ct);
                return CarWashAckResult.Stop(session.LyDoLoi);
            }
            if (session.PointHoldId != null) session.LedgerId = commit.Id; // LedgerId chỉ dùng cho bút toán điểm
        }
        else if (session.HetHanGiuDiemLuc <= now)
        {
            session.TrangThai = CarWashSessionStatus.QuaHan;
            session.KetThucLuc = now;
            session.LyDoLoi = "Quá hạn lệnh kích hoạt.";
            bay.TrangThaiThietBi = CarWashDeviceState.SanSang;
            await db.SaveChangesAsync(ct);
            return CarWashAckResult.Stop(session.LyDoLoi);
        }

        session.TrangThai = CarWashSessionStatus.DangRua;
        session.BatDauLuc = now;
        bay.TrangThaiThietBi = CarWashDeviceState.DangRua;
        await db.SaveChangesAsync(ct);
        return CarWashAckResult.Run();
    }

    /// <summary>ESP32 gọi POST /api/v1/iot/done khi kết thúc chu trình rửa hoặc sau khi ngắt relay theo lệnh STOP.</summary>
    public async Task<bool> HandleDoneAsync(
        int bayId,
        string? sessionCode,
        bool ok,
        string? reason,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sessionCode)) return false;

        await using var db = _dbf.Create();
        var now = Now;
        var code = sessionCode.Trim();

        var bay = await db.CarWashBays.FirstOrDefaultAsync(b => b.Id == bayId, ct);
        if (bay == null) return false;
        bay.LanCuoiOnline = now;

        var session = await db.CarWashSessions.FirstOrDefaultAsync(s => s.BayId == bayId && s.MaLuot == code, ct);
        if (session == null)
        {
            await db.SaveChangesAsync(ct);
            return false;
        }

        if (session.TrangThai == CarWashSessionStatus.DangRua)
        {
            if (session.YeuCauDung)
                session.TrangThai = CarWashSessionStatus.DaHuy;
            else if (ok)
                session.TrangThai = CarWashSessionStatus.HoanThanh;
            else
            {
                session.TrangThai = CarWashSessionStatus.ThatBai;
                session.LyDoLoi = Cut(string.IsNullOrWhiteSpace(reason) ? "Thiết bị gặp sự cố giữa chu trình rửa." : reason.Trim(), 300);
            }
            session.KetThucLuc = now;
            bay.TrangThaiThietBi = ok || session.YeuCauDung ? CarWashDeviceState.SanSang : CarWashDeviceState.Loi;
            await db.SaveChangesAsync(ct);
            if (session.TrangThai != CarWashSessionStatus.HoanThanh) await GiveMoneyBackAsync(session, ct);
        }
        else if (bay.TrangThaiThietBi == CarWashDeviceState.DangRua)
        {
            bay.TrangThaiThietBi = CarWashDeviceState.SanSang;
            await db.SaveChangesAsync(ct);
        }

        return true;
    }

    /// <summary>Dọn các lượt chờ quá hạn, yêu cầu chờ thanh toán quá 15 phút, lượt chạy bị treo và PointHolds hết hạn.</summary>
    public async Task<int> CleanupExpiredAsync(CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var now = Now;
        var changed = 0;

        var expiredPending = await db.CarWashSessions
            .Where(s => s.TrangThai == CarWashSessionStatus.ChoThietBi && s.HetHanGiuDiemLuc <= now)
            .Take(200)
            .ToListAsync(ct);
        foreach (var s in expiredPending)
        {
            s.TrangThai = CarWashSessionStatus.QuaHan;
            s.KetThucLuc = now;
            s.LyDoLoi ??= "Thiết bị không phản hồi trong thời gian quy định.";
            changed++;
        }

        var unpaidCutoff = now.Subtract(UnpaidRequestTimeout);
        var paidCutoff = now.Subtract(CarWashPaymentRules.HanBatMay);
        var expiredUnpaid = await db.CarWashSessions
            .Where(s => s.TrangThai == CarWashSessionStatus.ChoThanhToan &&
                        (s.NhanTienLuc == null ? s.TaoLuc <= unpaidCutoff : s.NhanTienLuc <= paidCutoff))
            .Take(200)
            .ToListAsync(ct);
        foreach (var s in expiredUnpaid)
        {
            s.TrangThai = CarWashSessionStatus.DaHuy;
            s.KetThucLuc = now;
            s.LyDoLoi = s.NhanTienLuc == null
                ? "Hết thời gian chờ thanh toán (15 phút)."
                : "Đã nhận tiền nhưng máy chưa chạy. Liên hệ trạm để được rửa lại hoặc hoàn tiền.";
            changed++;
        }

        var running = await db.CarWashSessions
            .Include(s => s.Bay)
            .Where(s => s.TrangThai == CarWashSessionStatus.DangRua && s.BatDauLuc != null)
            .Take(200)
            .ToListAsync(ct);
        foreach (var s in running)
        {
            var deadline = s.BatDauLuc!.Value.AddSeconds(s.ThoiLuongGiay).Add(_options.StaleRunningGrace);
            if (deadline <= now)
            {
                s.TrangThai = s.YeuCauDung ? CarWashSessionStatus.DaHuy : CarWashSessionStatus.HoanThanh;
                s.KetThucLuc = now;
                s.LyDoLoi ??= "Tự đóng lượt do thiết bị không gửi tín hiệu kết thúc.";
                if (s.Bay != null && s.Bay.TrangThaiThietBi == CarWashDeviceState.DangRua)
                    s.Bay.TrangThaiThietBi = CarWashDeviceState.SanSang;
                changed++;
            }
        }

        if (changed > 0)
            await db.SaveChangesAsync(ct);

        await _wallet.ReleaseExpiredAsync(ct);

        // Lượt trả bằng ví tiền đã đóng mà chưa chạy trọn: thả / trả lại tiền còn sót (máy chủ tắt giữa chừng, khóa chéo…).
        var canTra = await db.CarWashSessions.AsNoTracking()
            .Where(s => s.MoneyHoldId != null
                        && (s.TrangThai == CarWashSessionStatus.ThatBai || s.TrangThai == CarWashSessionStatus.QuaHan || s.TrangThai == CarWashSessionStatus.DaHuy)
                        && (db.MoneyHolds.Any(h => h.Id == s.MoneyHoldId && h.TrangThai == HoldStatus.DangGiu)
                            || (db.MoneyHolds.Any(h => h.Id == s.MoneyHoldId && h.TrangThai == HoldStatus.DaChot)
                                && !db.MoneyLedgers.Any(l => l.TenantId == s.TenantId && l.ReferenceId == s.MaLuot && l.Loai == MoneyEntryType.HoanLuot))))
            .OrderBy(s => s.Id).Take(50).ToListAsync(ct);
        foreach (var s in canTra) await GiveMoneyBackAsync(s, ct);
        return changed;
    }

    public async Task<List<CarWashBayView>> GetActiveBaysForTenantAsync(int tenantId, CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var now = Now;

        var bays = await db.CarWashBays.AsNoTracking()
            .Include(b => b.Station)
            .Where(b => b.TenantId == tenantId && b.DangHoatDong && b.Station != null && b.Station.DangHoatDong)
            .OrderBy(b => b.Station!.TenTram)
            .ThenBy(b => b.TenKhoang)
            .ToListAsync(ct);

        if (bays.Count == 0) return new();

        var bayIds = bays.Select(b => b.Id).ToList();
        var activeSessions = await db.CarWashSessions.AsNoTracking()
            .Where(s => bayIds.Contains(s.BayId) &&
                        (s.TrangThai == CarWashSessionStatus.DangRua ||
                         (s.TrangThai == CarWashSessionStatus.ChoThietBi && s.HetHanGiuDiemLuc > now)))
            .ToListAsync(ct);
        var byBay = activeSessions.GroupBy(s => s.BayId).ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Id).First());

        return bays.Select(b =>
        {
            byBay.TryGetValue(b.Id, out var active);
            var lanCuoi = _poll.LastSeen(b.Id, b.LanCuoiOnline);
            var online = CarWashRules.IsOnline(lanCuoi, now, _options.DeviceOnlineThreshold);
            var conLai = active != null ? CarWashRules.RemainingWashSeconds(active, now) : 0;
            return new CarWashBayView(
                b.Id, b.StationId, b.Station!.TenTram, b.MaThietBi, b.TenKhoang, b.MoTa,
                online, active != null, conLai, lanCuoi, b.ThietBi);
        }).ToList();
    }

    public async Task<List<CarWashPackage>> GetOpenPackagesForTenantAsync(int tenantId, CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        return await db.CarWashPackages.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.DangMo)
            .OrderBy(p => p.ThuTu)
            .ThenBy(p => p.GiaTien ?? decimal.MaxValue)
            .ThenBy(p => p.SoDiem ?? int.MaxValue)
            .ToListAsync(ct);
    }

    /// <summary>
    /// Trạng thái trực tiếp của lượt rửa (hỗ trợ cả khách đã đăng nhập lẫn khách vãng lai trả tiền không đăng nhập).
    /// Nếu phiên gắn CustomerId thì BẮT BUỘC đúng khách đó mới xem được.
    /// </summary>
    public async Task<CarWashSessionStatusDto?> GetCustomerSessionStatusAsync(
        int tenantId,
        int? customerId,
        string maLuot,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(maLuot)) return null;
        await using var db = _dbf.Create();
        var now = Now;

        var session = await db.CarWashSessions
            .Include(s => s.Bay)
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.MaLuot == maLuot.Trim(), ct);
        if (session == null) return null;

        if (session.CustomerId != null && session.CustomerId != customerId)
            return null;

        if (session.TrangThai == CarWashSessionStatus.ChoThietBi && session.HetHanGiuDiemLuc <= now)
        {
            session.TrangThai = CarWashSessionStatus.QuaHan;
            session.KetThucLuc = now;
            session.LyDoLoi ??= "Thiết bị không phản hồi trong thời gian quy định.";
            await db.SaveChangesAsync(ct);
            await _wallet.ReleaseExpiredAsync(ct);
        }
        else if (session.TrangThai == CarWashSessionStatus.ChoThanhToan && session.NhanTienLuc == null
                 && session.TaoLuc.Add(UnpaidRequestTimeout) <= now)
        {
            session.TrangThai = CarWashSessionStatus.DaHuy;
            session.KetThucLuc = now;
            session.LyDoLoi ??= "Hết thời gian chờ thanh toán (15 phút).";
            await db.SaveChangesAsync(ct);
        }

        string? qrPayload = null;
        string? bankName = null;
        string? bankAcc = null;
        string? bankOwner = null;
        string? transferContent = null;
        var tuNhanTien = false;

        if (session.TrangThai == CarWashSessionStatus.ChoThanhToan && session.SoTien > 0)
        {
            var setting = await GetSettingOnContextAsync(db, tenantId, ct);
            tuNhanTien = setting.TuNhanTien;
            transferContent = $"RUA XE {session.MaLuot}";
            if (setting.CoVietQr)
            {
                qrPayload = VietQrBuilder.BuildPayload(setting.BankBin, setting.BankAccountNo, session.SoTien, transferContent);
                bankName = setting.BankName ?? VietBanks.FindByBin(setting.BankBin)?.ShortName ?? setting.BankBin;
                bankAcc = setting.BankAccountNo;
                bankOwner = setting.BankAccountName;
            }
        }

        var conLai = CarWashRules.RemainingWashSeconds(session, now);
        var coTheBatMay = CarWashPaymentRules.CoTheBatMay(session, now);
        var done = !coTheBatMay && (session.TrangThai is CarWashSessionStatus.HoanThanh or CarWashSessionStatus.ThatBai
            or CarWashSessionStatus.QuaHan or CarWashSessionStatus.DaHuy);

        return new CarWashSessionStatusDto(
            session.MaLuot,
            session.TrangThai.ToString(),
            CarWashRules.StatusLabel(session.TrangThai),
            CarWashRules.PaymentMethodLabel(session.HinhThucThanhToan),
            session.Bay?.TenKhoang ?? "",
            session.TenGoi,
            session.SoDiem,
            session.SoTien,
            session.ThoiLuongGiay,
            conLai,
            done,
            session.LyDoLoi,
            qrPayload,
            bankName,
            bankAcc,
            bankOwner,
            transferContent,
            session.Bay != null && CarWashMachineRules.CanBamNut(session.Bay.ThietBi)
                ? CarWashMachineRules.Labels(session.ThietBi & CarWashMachineRules.KhachChon)
                : null,
            session.ThietBi & CarWashMachineRules.KhachChon,
            session.MayDangChay,
            session.Bay != null && CarWashMachineRules.ChonTrenDienThoai(session.Bay),
            tuNhanTien,
            session.NhanTienLuc != null,
            coTheBatMay,
            session.TrangThai == CarWashSessionStatus.DangRua || session.TrangThai == CarWashSessionStatus.ChoThietBi
                ? CarWashUsageRules.Remaining(session, session.TrangThai == CarWashSessionStatus.DangRua ? conLai : session.ThoiLuongGiay)
                : null,
            session.MoneyHoldId != null);
    }

    // ------------------------------------------------------------------ nội bộ

    private async Task<(bool Ok, string? Error, CarWashBay? Bay, CarWashPackage? Package)> ValidateTenantBayPackageAsync(
        AppDbContext db, int tenantId, int bayId, int packageId, DateTime now, CancellationToken ct)
    {
        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        if (tenant is not { DangHoatDong: true } || !SubscriptionRules.Evaluate(tenant, now).ChoDichVu)
            return (false, "Trạm đang tạm ngưng dịch vụ.", null, null);
        if (!TenantModules.IsEnabled(tenant, SourceModule.CarWash))
            return (false, TenantModules.DisabledMessage(SourceModule.CarWash), null, null);

        var bay = await db.CarWashBays.Include(b => b.Station)
            .FirstOrDefaultAsync(b => b.Id == bayId && b.TenantId == tenantId, ct);
        if (bay == null || !bay.DangHoatDong || bay.Station is not { DangHoatDong: true })
            return (false, "Không tìm thấy khoang rửa xe đang hoạt động.", null, null);

        if (!_poll.IsOnline(bay, now, _options.DeviceOnlineThreshold))
            return (false, "Khoang rửa này đang ngoại tuyến, chưa kết nối được thiết bị. Vui lòng chọn khoang khác hoặc báo nhân viên.", null, null);

        var pkg = await db.CarWashPackages.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == packageId && p.TenantId == tenantId && p.DangMo, ct);
        if (pkg == null || (pkg.StationId != null && pkg.StationId != bay.StationId))
            return (false, "Gói rửa xe không hợp lệ hoặc đã tạm ngưng.", null, null);
        if (pkg.ThoiLuongGiay <= 0 || (!pkg.HoTroDiem && !pkg.HoTroTien))
            return (false, "Cấu hình gói rửa xe chưa hợp lệ.", null, null);
        if (CarWashMachineRules.KiemTra(bay, pkg.ThietBi, pkg) is string thieuMay)
            return (false, thieuMay, null, null);

        return (true, null, bay, pkg);
    }

    private async Task<CarWashStartResult> DispatchWithOptionalHoldAsync(
        AppDbContext db,
        int tenantId,
        CarWashBay bay,
        CarWashPackage pkg,
        int? customerId,
        CarWashPaymentMethod method,
        int soDiem,
        decimal soTien,
        int giaTriMotDiemVnd,
        string nguoiKichHoat,
        string? nguoiXacNhanThanhToan,
        DateTime now,
        CancellationToken ct,
        CarWashPromoEvaluation? promo = null,
        string? nguoiThuId = null,
        string? ghiChuKhach = null)
    {
        var maLuot = CarWashRules.NewSessionCode(now);
        long? holdId = null;
        long? moneyHoldId = null;

        if (method == CarWashPaymentMethod.ViTien)
        {
            var giu = customerId == null
                ? WalletResult.Fail("Thiếu thông tin khách hàng.")
                : await _money.HoldAsync(customerId.Value, tenantId, soTien, maLuot, _options.HoldTimeout, $"Rửa xe: {pkg.TenGoi} – {bay.TenKhoang}", ct);
            if (!giu.Ok) return CarWashStartResult.Fail(giu.Error!);
            moneyHoldId = giu.Id;
        }

        if (soDiem > 0)
        {
            if (customerId == null)
                return CarWashStartResult.Fail("Thiếu thông tin khách hàng để trừ điểm.");
            var ghiChu = soTien > 0
                ? $"Rửa xe hỗn hợp: {pkg.TenGoi} – {bay.TenKhoang} (+{CarWashRules.FormatMoney(soTien)})"
                : $"Rửa xe: {pkg.TenGoi} – {bay.TenKhoang}";
            var hold = await _wallet.HoldAsync(
                customerId.Value, tenantId, soDiem, SourceModule.CarWash,
                maLuot, _options.HoldTimeout, ghiChu, ct);
            if (!hold.Ok || hold.Id == null)
                return CarWashStartResult.Fail(hold.Error ?? "Không đủ điểm hoặc chưa thể tạm giữ điểm.");
            holdId = hold.Id.Value;
        }

        var setting = await GetSettingOnContextAsync(db, tenantId, ct);
        var chiPhiDien = CarWashRules.CalculateElectricityCost(pkg.DienDuKienKwh, setting.DonGiaDienVnd);

        var hetHanLenh = now.Add(_options.CommandTtl);
        var hetHanGiu = now.Add(_options.HoldTimeout);
        var session = new CarWashSession
        {
            TenantId = tenantId,
            StationId = bay.StationId,
            BayId = bay.Id,
            PackageId = pkg.Id,
            CustomerId = customerId,
            MaLuot = maLuot,
            TenGoi = pkg.TenGoi,
            HinhThucThanhToan = method,
            SoDiem = soDiem,
            SoTien = soTien,
            GiaTriMotDiemVnd = giaTriMotDiemVnd,
            DienDuKienKwh = pkg.DienDuKienKwh,
            DonGiaDienVnd = setting.DonGiaDienVnd,
            ChiPhiDienVnd = chiPhiDien,
            ChiPhiVatTuVnd = pkg.ChiPhiVatTuVnd,
            PromotionId = promo?.PromotionId,
            TenKhuyenMai = promo?.TenKhuyenMai != null ? Cut(promo.TenKhuyenMai, 120) : null,
            SoTienGiam = promo?.SoTienGiam ?? 0m,
            SoDiemGiam = promo?.SoDiemGiam ?? 0,
            ThoiLuongGiay = pkg.ThoiLuongGiay,
            ThietBi = CarWashMachineRules.ChoLuot(bay.ThietBi, pkg.ThietBi),
            TheoTungMay = pkg.TheoTungMay,
            GiayXitNuoc = pkg.GiayXitNuoc,
            GiayBotTuyet = pkg.GiayBotTuyet,
            GiayHutBui = pkg.GiayHutBui,
            PointHoldId = holdId,
            MoneyHoldId = moneyHoldId,
            TrangThai = CarWashSessionStatus.ChoThietBi,
            TaoLuc = now,
            HetHanLenhLuc = hetHanLenh,
            HetHanGiuDiemLuc = hetHanGiu,
            NguoiKichHoat = Cut(nguoiKichHoat, 100),
            NguoiXacNhanThanhToan = nguoiXacNhanThanhToan != null ? Cut(nguoiXacNhanThanhToan, 100) : null,
            XacNhanThanhToanLuc = nguoiXacNhanThanhToan != null ? now : null,
            NguoiThuId = nguoiThuId,
            GhiChu = string.IsNullOrWhiteSpace(ghiChuKhach) ? null : Cut(ghiChuKhach.Trim(), 300),
        };

        try
        {
            db.CarWashSessions.Add(session);
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            _log.LogWarning(ex, "Xung đột khi tạo lượt rửa trên khoang {BayId}, hoàn tạm giữ {HoldId}.", bay.Id, holdId);
            if (holdId != null)
                await _wallet.ReleaseAsync(holdId.Value, "Khoang rửa vừa có lượt khác kích hoạt", ct);
            await GiveMoneyBackAsync(session, ct);
            return CarWashStartResult.Fail("Khoang rửa vừa có xe khác kích hoạt. Điểm và tiền trong ví của bạn chưa bị trừ, vui lòng chọn khoang khác.");
        }

        var dispatch = await _dispatcher.DispatchStartAsync(new IotWashStartCommand(bay.MaThietBi, maLuot, pkg.ThoiLuongGiay, hetHanLenh), ct);
        if (!dispatch.Ok)
        {
            session.TrangThai = CarWashSessionStatus.ThatBai;
            session.KetThucLuc = Now;
            session.LyDoLoi = Cut(dispatch.Error ?? "Không gửi được lệnh tới thiết bị", 300);
            await db.SaveChangesAsync(ct);
            if (holdId != null)
                await _wallet.ReleaseAsync(holdId.Value, session.LyDoLoi, ct);
            await GiveMoneyBackAsync(session, ct);
            return CarWashStartResult.Fail("Không thể gửi lệnh tới thiết bị rửa xe. Điểm và tiền trong ví của bạn chưa bị trừ.");
        }

        return CarWashStartResult.Success(maLuot, session.Id);
    }

    private static async Task<List<CarWashPromotion>> LoadActivePromotionsAsync(AppDbContext db, int tenantId, DateTime now, CancellationToken ct)
    {
        var all = await db.CarWashPromotions.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.DangBat)
            .OrderByDescending(p => p.UuTien)
            .ThenBy(p => p.Id)
            .ToListAsync(ct);
        return all.Where(p => CarWashPromoRules.IsActiveAt(p, now)).ToList();
    }

    private async Task<CarWashCustomerPromoContext> BuildPromoContextAsync(
        AppDbContext db,
        int tenantId,
        int? customerId,
        List<CarWashPromotion> activePromos,
        DateTime now,
        CancellationToken ct)
    {
        if (customerId is not int cid)
            return new CarWashCustomerPromoContext { CustomerId = null };

        var monthStart = CarWashPromoRules.GetCycleStart(CarWashPromoCycle.ThangDuongLich, now);
        var rollingStart = CarWashPromoRules.GetCycleStart(CarWashPromoCycle.BaMuoiNgayGanNhat, now);
        var earliest = monthStart < rollingStart ? monthStart : rollingStart;

        var totalPrior = await db.CarWashSessions.AsNoTracking()
            .CountAsync(s => s.TenantId == tenantId && s.CustomerId == cid && s.TrangThai == CarWashSessionStatus.HoanThanh, ct);

        var recent = await db.CarWashSessions.AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.CustomerId == cid && s.TaoLuc >= earliest &&
                        (s.TrangThai == CarWashSessionStatus.HoanThanh ||
                         s.TrangThai == CarWashSessionStatus.DangRua ||
                         (s.TrangThai == CarWashSessionStatus.ChoThietBi && s.HetHanGiuDiemLuc > now)))
            .Select(s => new { s.TaoLuc, s.TrangThai, s.HinhThucThanhToan, s.PromotionId })
            .ToListAsync(ct);

        bool IsPaidCompleted(CarWashSessionStatus st, CarWashPaymentMethod m) =>
            st == CarWashSessionStatus.HoanThanh && m is not (CarWashPaymentMethod.BatThu or CarWashPaymentMethod.KhuyenMaiMienPhi);

        var paidMonth = recent.Count(x => x.TaoLuc >= monthStart && IsPaidCompleted(x.TrangThai, x.HinhThucThanhToan));
        var paid30 = recent.Count(x => x.TaoLuc >= rollingStart && IsPaidCompleted(x.TrangThai, x.HinhThucThanhToan));

        var freeMonth = recent
            .Where(x => x.TaoLuc >= monthStart && x.HinhThucThanhToan == CarWashPaymentMethod.KhuyenMaiMienPhi && x.PromotionId != null)
            .GroupBy(x => x.PromotionId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());
        var free30 = recent
            .Where(x => x.TaoLuc >= rollingStart && x.HinhThucThanhToan == CarWashPaymentMethod.KhuyenMaiMienPhi && x.PromotionId != null)
            .GroupBy(x => x.PromotionId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        var kwhByHours = new Dictionary<int, decimal>();
        if (_chargingStats != null)
        {
            var distinctHours = activePromos
                .Where(p => p.Loai == CarWashPromoType.ComboSacRua)
                .Select(p => Math.Clamp(p.SacTrongSoGio, 1, 168))
                .Distinct()
                .ToList();
            foreach (var h in distinctHours)
            {
                kwhByHours[h] = await _chargingStats.GetRecentChargedKwhAsync(cid, tenantId, now.AddHours(-h), ct);
            }
        }

        return new CarWashCustomerPromoContext
        {
            CustomerId = cid,
            TongLuotHoanThanhTruocDay = totalPrior,
            LuotTraPhiThangNay = paidMonth,
            LuotTraPhi30Ngay = paid30,
            LuotMienPhiDaDungThangNay = freeMonth,
            LuotMienPhiDaDung30Ngay = free30,
            KwhSacTheoSoGio = kwhByHours,
        };
    }

    private static async Task<CarWashSetting> GetSettingOnContextAsync(AppDbContext db, int tenantId, CancellationToken ct) =>
        await db.CarWashSettings.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct)
        ?? new CarWashSetting { TenantId = tenantId, ChoPhepThanhToanHonHop = true, GiaTriMotDiemVnd = 1000 };

    private static async Task ExpireBayPendingSessionsAsync(AppDbContext db, int bayId, DateTime now, CancellationToken ct)
    {
        var stale = await db.CarWashSessions
            .Where(s => s.BayId == bayId && s.TrangThai == CarWashSessionStatus.ChoThietBi && s.HetHanGiuDiemLuc <= now)
            .ToListAsync(ct);
        if (stale.Count == 0) return;

        foreach (var s in stale)
        {
            s.TrangThai = CarWashSessionStatus.QuaHan;
            s.KetThucLuc = now;
            s.LyDoLoi ??= "Thiết bị không phản hồi trong thời gian quy định.";
        }
        await db.SaveChangesAsync(ct);
    }

    private static Task<bool> IsBayBusyAsync(AppDbContext db, int bayId, DateTime now, CancellationToken ct) =>
        db.CarWashSessions.AnyAsync(s =>
            s.BayId == bayId &&
            (s.TrangThai == CarWashSessionStatus.DangRua ||
             (s.TrangThai == CarWashSessionStatus.ChoThietBi && s.HetHanGiuDiemLuc > now)), ct);

    private static string Cut(string s, int n) => s.Length > n ? s[..n] : s;
}
