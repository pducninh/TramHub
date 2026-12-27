using TramHub.Core.Shared.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using TramHub.Core.CarWash;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Iot;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.CarWash;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared.Wallet;

namespace TramHub.Tests;

/// <summary>Kiểm thử trọn luồng Rửa xe tự động IoT: Hold → Poll → ACK → Commit/Release, quá hạn, dừng khẩn, xác thực thiết bị và cô lập chủ đầu tư.</summary>
public class CarWashTests
{
    private readonly DbContextOptions<AppDbContext> _dbOptions;
    private readonly SystemDbFactory _dbf;
    private readonly TestClock _clock = new();
    private readonly CarWashOptions _options = new()
    {
        HoldTimeoutSeconds = 8,
        CommandTtlSeconds = 6,
        DeviceOnlineThresholdSeconds = 15,
        StaleRunningGraceSeconds = 60,
        PollIntervalMs = 2000,
    };
    private readonly WalletService _wallet;
    private readonly HttpPollingCarWashDispatcher _dispatcher;
    private readonly CarWashService _service;

    private const int TenantA = 1, TenantB = 2;
    private const int StationA = 10, StationB = 20;
    private const int CustomerId = 100;
    private const int BayA = 1, BayB = 2;
    private const int PackageA = 1;
    private readonly string _secretA;
    private readonly string _secretB;

    public CarWashTests()
    {
        _dbOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("carwash-" + Guid.NewGuid())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _dbf = new SystemDbFactory(_dbOptions);
        _secretA = CarWashRules.GenerateDeviceSecret();
        _secretB = CarWashRules.GenerateDeviceSecret();

        using var db = _dbf.Create();
        db.Tenants.AddRange(
            new Tenant { Id = TenantA, Ten = "Chủ A", Slug = "chu-a", EnableLoyalty = true, EnableCarWashIoT = true },
            new Tenant { Id = TenantB, Ten = "Chủ B", Slug = "chu-b", EnableLoyalty = true, EnableCarWashIoT = false });
        db.Stations.AddRange(
            new Station { Id = StationA, TenantId = TenantA, MaTram = "C.TEST01", TenTram = "Trạm A" },
            new Station { Id = StationB, TenantId = TenantB, MaTram = "C.TEST02", TenTram = "Trạm B" });
        db.Customers.Add(new Customer { Id = CustomerId, SoDienThoai = "0901234567", HoTen = "Nguyễn Văn A" });
        db.CarWashBays.AddRange(
            new CarWashBay
            {
                Id = BayA, TenantId = TenantA, StationId = StationA,
                MaThietBi = "CW-A-01", TenKhoang = "Khoang 1",
                DeviceSecretHash = CarWashRules.HashDeviceSecret(_secretA),
                DangHoatDong = true,
            },
            new CarWashBay
            {
                Id = BayB, TenantId = TenantB, StationId = StationB,
                MaThietBi = "CW-B-01", TenKhoang = "Khoang B1",
                DeviceSecretHash = CarWashRules.HashDeviceSecret(_secretB),
                DangHoatDong = true,
            });
        db.CarWashPackages.Add(new CarWashPackage
        {
            Id = PackageA, TenantId = TenantA, StationId = null,
            TenGoi = "Rửa nhanh 3 phút", ThoiLuongGiay = 180, SoDiem = 50, DangMo = true,
        });
        db.SaveChanges();

        _wallet = new WalletService(_dbf, _clock);
        _dispatcher = new HttpPollingCarWashDispatcher(_dbf, _clock, _options);
        _service = new CarWashService(_dbf, _wallet, _dispatcher, _options, _clock, NullLogger<CarWashService>.Instance);
    }

    private async Task BringBayAOnlineAsync()
    {
        var poll = await _service.HandlePollAsync(BayA, "CW-A-01", "10.0.0.1", "1.0.0");
        Assert.Equal(IotPollCommandKind.Idle, poll.Kind);
    }

    [Fact]
    public async Task Happy_path_hold_poll_ack_commit_and_done()
    {
        await _wallet.EarnAsync(CustomerId, TenantA, 100, SourceModule.Loyalty, "PHIEN-CW-1");
        await BringBayAOnlineAsync();

        var start = await _service.StartByCustomerAsync(CustomerId, TenantA, BayA, PackageA);
        Assert.True(start.Ok, start.Error);
        Assert.NotNull(start.MaLuot);
        // Đã tạm giữ 50 điểm → khả dụng còn 50, nhưng sổ cái chưa có bút toán trừ.
        Assert.Equal(50, await _wallet.GetAvailableAsync(CustomerId, TenantA));

        _clock.Advance(TimeSpan.FromSeconds(2));
        var poll = await _service.HandlePollAsync(BayA, "CW-A-01", "10.0.0.1", "1.0.0");
        Assert.Equal(IotPollCommandKind.Start, poll.Kind);
        Assert.Equal(start.MaLuot, poll.SessionCode);
        Assert.Equal(180, poll.DurationSec);
        Assert.Equal(4, poll.ExpiresInSec); // 6s TTL - 2s = 4s

        _clock.Advance(TimeSpan.FromSeconds(1));
        var ack = await _service.HandleAckAsync(BayA, start.MaLuot, ok: true, reason: null);
        Assert.True(ack.Allow);
        Assert.Equal("RUN", ack.Cmd);

        // ACK gửi lặp lũy đẳng — không trừ hai lần.
        var ackDup = await _service.HandleAckAsync(BayA, start.MaLuot, ok: true, reason: null);
        Assert.True(ackDup.Allow);
        Assert.Equal(50, await _wallet.GetAvailableAsync(CustomerId, TenantA));

        await using (var db = _dbf.Create())
        {
            var tru = Assert.Single(await db.PointLedgers.Where(l => l.Loai == LedgerType.Tru).ToListAsync());
            Assert.Equal((-50, SourceModule.CarWash, start.MaLuot), (tru.SoDiem, tru.SourceModule, tru.ReferenceId));
            var s = await db.CarWashSessions.SingleAsync(x => x.MaLuot == start.MaLuot);
            Assert.Equal(CarWashSessionStatus.DangRua, s.TrangThai);
            Assert.Equal(tru.Id, s.LedgerId);
        }

        // Kết thúc rửa → giải phóng khoang.
        _clock.Advance(TimeSpan.FromSeconds(180));
        Assert.True(await _service.HandleDoneAsync(BayA, start.MaLuot, ok: true, reason: null));

        await using (var db = _dbf.Create())
        {
            var s = await db.CarWashSessions.SingleAsync(x => x.MaLuot == start.MaLuot);
            Assert.Equal(CarWashSessionStatus.HoanThanh, s.TrangThai);
            var bay = await db.CarWashBays.SingleAsync(b => b.Id == BayA);
            Assert.Equal(CarWashDeviceState.SanSang, bay.TrangThaiThietBi);
        }
    }

    [Fact]
    public async Task Ack_in_grace_window_between_command_ttl_and_hold_timeout_commits_safely()
    {
        await _wallet.EarnAsync(CustomerId, TenantA, 100, SourceModule.Loyalty, "PHIEN-CW-2");
        await BringBayAOnlineAsync();

        var start = await _service.StartByCustomerAsync(CustomerId, TenantA, BayA, PackageA);
        Assert.True(start.Ok);

        // t=5s: ESP32 kịp lấy lệnh START (còn 1s).
        _clock.Advance(TimeSpan.FromSeconds(5));
        var poll1 = await _service.HandlePollAsync(BayA, "CW-A-01", null, null);
        Assert.Equal(IotPollCommandKind.Start, poll1.Kind);
        Assert.Equal(1, poll1.ExpiresInSec);

        // t=6.5s: Quá hạn lệnh START (6s) → poll không phát lại lệnh cũ nữa.
        _clock.Advance(TimeSpan.FromMilliseconds(1500));
        var poll2 = await _service.HandlePollAsync(BayA, "CW-A-01", null, null);
        Assert.Equal(IotPollCommandKind.Idle, poll2.Kind);

        // t=7s: ACK của lệnh đã nhận ở t=5s kịp về trước mốc Hold 8s → vẫn chốt trừ điểm bình thường.
        _clock.Advance(TimeSpan.FromMilliseconds(500));
        var ack = await _service.HandleAckAsync(BayA, start.MaLuot, ok: true, reason: null);
        Assert.True(ack.Allow);
        Assert.Equal(50, await _wallet.GetAvailableAsync(CustomerId, TenantA));
    }

    [Fact]
    public async Task Late_ack_after_hold_timeout_is_rejected_with_stop_and_no_charge()
    {
        await _wallet.EarnAsync(CustomerId, TenantA, 100, SourceModule.Loyalty, "PHIEN-CW-3");
        await BringBayAOnlineAsync();

        var start = await _service.StartByCustomerAsync(CustomerId, TenantA, BayA, PackageA);
        Assert.True(start.Ok);
        Assert.Equal(50, await _wallet.GetAvailableAsync(CustomerId, TenantA));

        // Quá 8 giây tạm giữ → điểm khả dụng tự động trả lại 100.
        _clock.Advance(TimeSpan.FromSeconds(9));
        Assert.Equal(100, await _wallet.GetAvailableAsync(CustomerId, TenantA));

        // ACK đến muộn → từ chối và yêu cầu ESP32 STOP ngay, không trừ điểm.
        var late = await _service.HandleAckAsync(BayA, start.MaLuot, ok: true, reason: null);
        Assert.False(late.Allow);
        Assert.Equal("STOP", late.Cmd);
        Assert.Equal(100, await _wallet.GetAvailableAsync(CustomerId, TenantA));

        await using var db = _dbf.Create();
        Assert.Empty(await db.PointLedgers.Where(l => l.Loai == LedgerType.Tru).ToListAsync());
        var s = await db.CarWashSessions.SingleAsync(x => x.MaLuot == start.MaLuot);
        Assert.Equal(CarWashSessionStatus.QuaHan, s.TrangThai);
    }

    [Fact]
    public async Task Device_ack_failure_releases_hold_immediately()
    {
        await _wallet.EarnAsync(CustomerId, TenantA, 100, SourceModule.Loyalty, "PHIEN-CW-4");
        await BringBayAOnlineAsync();

        var start = await _service.StartByCustomerAsync(CustomerId, TenantA, BayA, PackageA);
        Assert.True(start.Ok);
        Assert.Equal(50, await _wallet.GetAvailableAsync(CustomerId, TenantA));

        _clock.Advance(TimeSpan.FromSeconds(2));
        var ack = await _service.HandleAckAsync(BayA, start.MaLuot, ok: false, reason: "Lỗi relay nguồn");
        Assert.False(ack.Allow);
        Assert.Equal("STOP", ack.Cmd);
        // Điểm được trả lại ngay lập tức (không phải chờ hết 8 giây).
        Assert.Equal(100, await _wallet.GetAvailableAsync(CustomerId, TenantA));

        await using var db = _dbf.Create();
        var s = await db.CarWashSessions.SingleAsync(x => x.MaLuot == start.MaLuot);
        Assert.Equal(CarWashSessionStatus.ThatBai, s.TrangThai);
        Assert.Contains("relay", s.LyDoLoi);
    }

    [Fact]
    public async Task Offline_or_busy_bay_is_blocked_without_holding_points()
    {
        await _wallet.EarnAsync(CustomerId, TenantA, 100, SourceModule.Loyalty, "PHIEN-CW-5");

        // Chưa poll lần nào → ngoại tuyến.
        var offline = await _service.StartByCustomerAsync(CustomerId, TenantA, BayA, PackageA);
        Assert.False(offline.Ok);
        Assert.Contains("ngoại tuyến", offline.Error);
        Assert.Equal(100, await _wallet.GetAvailableAsync(CustomerId, TenantA));

        await BringBayAOnlineAsync();
        var first = await _service.StartByCustomerAsync(CustomerId, TenantA, BayA, PackageA);
        Assert.True(first.Ok);

        // Kích hoạt lượt thứ hai trên cùng khoang đang chờ → chặn ngay, không giữ thêm điểm.
        var second = await _service.StartByCustomerAsync(CustomerId, TenantA, BayA, PackageA);
        Assert.False(second.Ok);
        Assert.Contains("đang có xe", second.Error);
        Assert.Equal(50, await _wallet.GetAvailableAsync(CustomerId, TenantA));
    }

    [Fact]
    public async Task Emergency_stop_cancels_pending_with_release_and_sends_stop_when_running()
    {
        await _wallet.EarnAsync(CustomerId, TenantA, 100, SourceModule.Loyalty, "PHIEN-CW-6");
        await BringBayAOnlineAsync();

        // Trường hợp 1: Dừng khi đang chờ thiết bị → hủy ngay + trả tạm giữ.
        var s1 = await _service.StartByCustomerAsync(CustomerId, TenantA, BayA, PackageA);
        Assert.True(s1.Ok);
        var (ok1, _) = await _service.RequestEmergencyStopAsync(TenantA, BayA, "Quản lý");
        Assert.True(ok1);
        Assert.Equal(100, await _wallet.GetAvailableAsync(CustomerId, TenantA));

        // Trường hợp 2: Dừng khi đang rửa → poll tiếp theo nhận STOP.
        var s2 = await _service.StartByCustomerAsync(CustomerId, TenantA, BayA, PackageA);
        Assert.True(s2.Ok);
        Assert.True((await _service.HandleAckAsync(BayA, s2.MaLuot, ok: true, reason: null)).Allow);

        var (ok2, _) = await _service.RequestEmergencyStopAsync(TenantA, BayA, "Quản lý");
        Assert.True(ok2);

        var poll = await _service.HandlePollAsync(BayA, "CW-A-01", null, null);
        Assert.Equal(IotPollCommandKind.Stop, poll.Kind);
        Assert.Equal(s2.MaLuot, poll.SessionCode);

        Assert.True(await _service.HandleDoneAsync(BayA, s2.MaLuot, ok: true, reason: null));
        await using var db = _dbf.Create();
        var sess = await db.CarWashSessions.SingleAsync(x => x.MaLuot == s2.MaLuot);
        Assert.Equal(CarWashSessionStatus.DaHuy, sess.TrangThai);
    }

    [Fact]
    public async Task Device_auth_checks_secret_and_tenant_module_flag()
    {
        Assert.NotNull(await _service.AuthenticateDeviceAsync("cw-a-01", _secretA));
        Assert.Null(await _service.AuthenticateDeviceAsync("CW-A-01", "sai-khoa"));
        Assert.Null(await _service.AuthenticateDeviceAsync("CW-KHONG-TON-TAI", _secretA));
        // Chủ B chưa bật EnableCarWashIoT → từ chối xác thực thiết bị.
        Assert.Null(await _service.AuthenticateDeviceAsync("CW-B-01", _secretB));
    }

    [Fact]
    public async Task Cleanup_closes_stale_running_session_and_frees_bay()
    {
        await BringBayAOnlineAsync();
        var manual = await _service.StartManualAsync(TenantA, BayA, 30, "Bật thử 30s", "Chủ trạm");
        Assert.True(manual.Ok);
        Assert.True((await _service.HandleAckAsync(BayA, manual.MaLuot, ok: true, reason: null)).Allow);

        // Giả lập ESP32 mất mạng không gửi done: quá 30s + 60s dự phòng = 95s.
        _clock.Advance(TimeSpan.FromSeconds(95));
        var cleaned = await _service.CleanupExpiredAsync();
        Assert.Equal(1, cleaned);

        await using var db = _dbf.Create();
        var s = await db.CarWashSessions.SingleAsync(x => x.MaLuot == manual.MaLuot);
        Assert.Equal(CarWashSessionStatus.HoanThanh, s.TrangThai);
        var bay = await db.CarWashBays.SingleAsync(b => b.Id == BayA);
        Assert.Equal(CarWashDeviceState.SanSang, bay.TrangThaiThietBi);
    }

    [Fact]
    public async Task Multi_tenant_query_filter_isolates_carwash_tables()
    {
        await using var dbA = new AppDbContext(_dbOptions, new FixedTenantContext(TenantA));
        await using var dbB = new AppDbContext(_dbOptions, new FixedTenantContext(TenantB));

        Assert.Equal(["CW-A-01"], await dbA.CarWashBays.Select(b => b.MaThietBi).ToListAsync());
        Assert.Equal(["CW-B-01"], await dbB.CarWashBays.Select(b => b.MaThietBi).ToListAsync());
        Assert.Single(await dbA.CarWashPackages.ToListAsync());
        Assert.Empty(await dbB.CarWashPackages.ToListAsync());

        // Cấm chủ B ghi bản ghi vào chủ A.
        dbB.CarWashPackages.Add(new CarWashPackage { TenantId = TenantA, TenGoi = "Gói lậu", ThoiLuongGiay = 60, SoDiem = 10 });
        await Assert.ThrowsAsync<InvalidOperationException>(() => dbB.SaveChangesAsync());
    }

    [Fact]
    public void Rules_normalize_codes_and_enforce_command_ttl_shorter_than_hold()
    {
        Assert.Equal("CW-01_A", CarWashRules.NormalizeDeviceCode(" cw-01_a "));
        Assert.Null(CarWashRules.NormalizeDeviceCode("ab"));
        Assert.Null(CarWashRules.NormalizeDeviceCode("CW 01!"));
        Assert.Equal("3 phút", CarWashRules.FormatDuration(180));
        Assert.Equal("1 phút 30 giây", CarWashRules.FormatDuration(90));
        Assert.Equal("45 giây", CarWashRules.FormatDuration(45));

        var misconfigured = new CarWashOptions { HoldTimeoutSeconds = 8, CommandTtlSeconds = 12 };
        Assert.True(misconfigured.CommandTtl < misconfigured.HoldTimeout);
        Assert.Equal(TimeSpan.FromSeconds(7), misconfigured.CommandTtl);
    }

    [Fact]
    public void VietQr_builder_generates_valid_napas_emvco_payload_and_crc16()
    {
        var payload = VietQrBuilder.BuildPayload("970436", "0123456789", 30000, "Rửa xe CW-261210-ABCD");
        Assert.NotNull(payload);
        Assert.StartsWith("000201010212", payload); // Format 01 + Dynamic QR 12
        Assert.Contains("A000000727", payload);     // NAPAS GUID
        Assert.Contains("970436", payload);         // Vietcombank BIN
        Assert.Contains("0123456789", payload);     // STK
        Assert.Contains("QRIBFTTA", payload);       // Chuyển nhanh tài khoản
        Assert.Contains("5303704", payload);        // VND
        Assert.Contains("540530000", payload);      // 30000 đ
        Assert.Contains("5802VN", payload);
        Assert.Contains("RUA XE CW-261210-ABCD", payload); // Đã bỏ dấu tiếng Việt

        // Kiểm tra lại CRC-16/CCITT-FALSE ở 4 ký tự cuối
        var withoutCrc = payload[..^4];
        var crc = payload[^4..];
        Assert.Equal(VietQrBuilder.ComputeCrc16Ccitt(withoutCrc), crc);

        // Thiếu BIN hoặc BIN sai → trả null
        Assert.Null(VietQrBuilder.BuildPayload("123", "0123456789", 30000, "Test"));
        Assert.Null(VietQrBuilder.BuildPayload("970436", "", 30000, "Test"));
    }

    [Fact]
    public void Mixed_payment_calculation_is_exact_and_never_negative()
    {
        // Gói 30.000đ, 1 điểm = 500đ, khách có 24 điểm → dùng 24 điểm (-12.000đ), trả thêm 18.000đ
        var m1 = CarWashRules.CalculateMixedPayment(30000, 500, availablePoints: 24);
        Assert.Equal((24, 12000m, 18000m), (m1.SoDiemDung, m1.TienGiamVnd, m1.SoTienCanTra));

        // Khách có 100 điểm (dư hơn giá gói 60 điểm) → chỉ dùng tối đa 60 điểm, tiền trả thêm = 0đ
        var m2 = CarWashRules.CalculateMixedPayment(30000, 500, availablePoints: 100);
        Assert.Equal((60, 30000m, 0m), (m2.SoDiemDung, m2.TienGiamVnd, m2.SoTienCanTra));

        // Khách chỉ muốn dùng 10 điểm
        var m3 = CarWashRules.CalculateMixedPayment(30000, 500, availablePoints: 24, requestedPoints: 10);
        Assert.Equal((10, 5000m, 25000m), (m3.SoDiemDung, m3.TienGiamVnd, m3.SoTienCanTra));
    }

    [Fact]
    public async Task Cash_vietqr_guest_request_does_not_lock_bay_until_approved_and_starts_machine()
    {
        // Thêm gói chỉ bán bằng tiền (không đặt SoDiem) + cấu hình VietQR
        await using (var db = _dbf.Create())
        {
            db.CarWashPackages.Add(new CarWashPackage
            {
                Id = 2, TenantId = TenantA, TenGoi = "Rửa bọt tuyết", ThoiLuongGiay = 240,
                GiaTien = 35000, SoDiem = null, DangMo = true,
            });
            db.CarWashSettings.Add(new CarWashSetting
            {
                TenantId = TenantA, BankBin = "970422", BankName = "MB Bank",
                BankAccountNo = "9999888877", BankAccountName = "VU THI HONG THANH",
                ChoPhepThanhToanHonHop = true, GiaTriMotDiemVnd = 1000,
            });
            await db.SaveChangesAsync();
        }

        await BringBayAOnlineAsync();

        // Khách vãng lai (customerId = null) tạo yêu cầu VietQR 35.000đ
        var req = await _service.CreatePaymentRequestAsync(null, TenantA, BayA, packageId: 2,
            dungDiemHonHop: false, soDiemMuonDung: null, dungChuyenKhoanQr: true);
        Assert.True(req.Ok, req.Error);

        // Chưa duyệt → khoang KHÔNG bị khóa, poll vẫn trả IDLE, trạng thái có chuỗi VietQR
        var pollBefore = await _service.HandlePollAsync(BayA, "CW-A-01", null, null);
        Assert.Equal(IotPollCommandKind.Idle, pollBefore.Kind);

        var status = await _service.GetCustomerSessionStatusAsync(TenantA, null, req.MaLuot!);
        Assert.NotNull(status);
        Assert.Equal("ChoThanhToan", status!.TrangThai);
        Assert.Equal(35000m, status.SoTien);
        Assert.NotNull(status.VietQrPayload);
        Assert.Contains("970422", status.VietQrPayload);

        // Nhân viên duyệt đã nhận chuyển khoản → máy nhận lệnh START ngay
        var approved = await _service.ApprovePaymentRequestAsync(TenantA, req.SessionId!.Value, "Nhân viên A");
        Assert.True(approved.Ok, approved.Error);

        var pollAfter = await _service.HandlePollAsync(BayA, "CW-A-01", null, null);
        Assert.Equal(IotPollCommandKind.Start, pollAfter.Kind);
        Assert.Equal(req.MaLuot, pollAfter.SessionCode);
        Assert.Equal(240, pollAfter.DurationSec);

        var ack = await _service.HandleAckAsync(BayA, req.MaLuot, ok: true, reason: null);
        Assert.True(ack.Allow);
        Assert.True(await _service.HandleDoneAsync(BayA, req.MaLuot, ok: true, reason: null));
    }

    [Fact]
    public async Task Mixed_payment_holds_points_only_on_approval_and_commits_on_ack()
    {
        await _wallet.EarnAsync(CustomerId, TenantA, 12, SourceModule.Loyalty, "PHIEN-MIX-1");
        await using (var db = _dbf.Create())
        {
            db.CarWashPackages.Add(new CarWashPackage
            {
                Id = 3, TenantId = TenantA, TenGoi = "Rửa tiêu chuẩn", ThoiLuongGiay = 180,
                GiaTien = 30000, SoDiem = 40, DangMo = true,
            });
            db.CarWashSettings.Add(new CarWashSetting
            {
                TenantId = TenantA, BankBin = "970436", BankName = "Vietcombank",
                BankAccountNo = "0123456789", ChoPhepThanhToanHonHop = true, GiaTriMotDiemVnd = 1000,
            });
            await db.SaveChangesAsync();
        }

        await BringBayAOnlineAsync();

        // Khách có 12 điểm (= 12.000đ) + gói 30.000đ → cần trả thêm 18.000đ
        var req = await _service.CreatePaymentRequestAsync(CustomerId, TenantA, BayA, packageId: 3,
            dungDiemHonHop: true, soDiemMuonDung: null, dungChuyenKhoanQr: true);
        Assert.True(req.Ok, req.Error);

        // Khi mới tạo QR chờ thanh toán → CHƯA tạm giữ điểm!
        Assert.Equal(12, await _wallet.GetAvailableAsync(CustomerId, TenantA));

        var st = await _service.GetCustomerSessionStatusAsync(TenantA, CustomerId, req.MaLuot!);
        Assert.Equal((12, 18000m), (st!.SoDiem, st.SoTien));
        Assert.Contains("540518000", st.VietQrPayload!); // QR đúng số tiền 18.000đ

        // Nhân viên xác nhận đã nhận 18.000đ → lúc này mới Hold 12 điểm và gửi START
        var approved = await _service.ApprovePaymentRequestAsync(TenantA, req.SessionId!.Value, "Chủ trạm");
        Assert.True(approved.Ok, approved.Error);
        Assert.Equal(0, await _wallet.GetAvailableAsync(CustomerId, TenantA));

        // ESP32 ACK → Commit chính thức 12 điểm
        var ack = await _service.HandleAckAsync(BayA, req.MaLuot, ok: true, reason: null);
        Assert.True(ack.Allow);

        await using (var db = _dbf.Create())
        {
            var s = await db.CarWashSessions.SingleAsync(x => x.MaLuot == req.MaLuot);
            Assert.Equal(CarWashPaymentMethod.HonHopQr, s.HinhThucThanhToan);
            Assert.Equal(18000m, s.SoTien);
            Assert.Equal(12, s.SoDiem);
            Assert.NotNull(s.LedgerId);
            Assert.Equal("Chủ trạm", s.NguoiXacNhanThanhToan);
        }
    }

    [Fact]
    public async Task Counter_paid_start_and_unpaid_timeout_cleanup_work()
    {
        await _wallet.EarnAsync(CustomerId, TenantA, 10, SourceModule.Loyalty, "PHIEN-COUNTER-1");
        await using (var db = _dbf.Create())
        {
            db.CarWashPackages.Add(new CarWashPackage
            {
                Id = 4, TenantId = TenantA, TenGoi = "Rửa nhanh tiền mặt", ThoiLuongGiay = 120,
                GiaTien = 25000, SoDiem = null, DangMo = true,
            });
            db.CarWashSettings.Add(new CarWashSetting
            {
                TenantId = TenantA, ChoPhepThanhToanHonHop = true, GiaTriMotDiemVnd = 500,
            });
            await db.SaveChangesAsync();
        }

        await BringBayAOnlineAsync();

        // 1. Tạo yêu cầu chờ thanh toán rồi bỏ quên 16 phút → Cleanup tự hủy
        var abandoned = await _service.CreatePaymentRequestAsync(null, TenantA, BayA, packageId: 4,
            dungDiemHonHop: false, soDiemMuonDung: null, dungChuyenKhoanQr: false);
        Assert.True(abandoned.Ok);
        _clock.Advance(TimeSpan.FromMinutes(16));
        Assert.True(await _service.CleanupExpiredAsync() >= 1);

        await using (var db = _dbf.Create())
        {
            var s = await db.CarWashSessions.SingleAsync(x => x.MaLuot == abandoned.MaLuot);
            Assert.Equal(CarWashSessionStatus.DaHuy, s.TrangThai);
        }

        // 2. Nhân viên thu tiền tại quầy kết hợp 10 điểm (-5.000đ) + 20.000đ tiền mặt
        await BringBayAOnlineAsync();
        var counter = await _service.StartPaidAtCounterAsync(TenantA, BayA, packageId: 4,
            laChuyenKhoan: false, customerPhone: "0901234567", dungDiemHonHop: true, nguoiThu: "Thu ngân", khachDaXacMinhId: CustomerId);
        Assert.True(counter.Ok, counter.Error);

        var ack = await _service.HandleAckAsync(BayA, counter.MaLuot, ok: true, reason: null);
        Assert.True(ack.Allow);
        Assert.Equal(0, await _wallet.GetAvailableAsync(CustomerId, TenantA));

        await using (var db = _dbf.Create())
        {
            var s = await db.CarWashSessions.SingleAsync(x => x.MaLuot == counter.MaLuot);
            Assert.Equal(CarWashPaymentMethod.HonHopTienMat, s.HinhThucThanhToan);
            Assert.Equal(20000m, s.SoTien);
            Assert.Equal(10, s.SoDiem);
            Assert.NotNull(s.LedgerId);
        }
    }

    [Fact]
    public void CarWashStats_aggregates_revenue_points_faults_and_exports_valid_excel()
    {
        var day1 = new DateTime(2026, 12, 8, 9, 0, 0);
        var day2 = new DateTime(2026, 12, 9, 14, 30, 0);
        var rows = new List<CarWashStatRow>
        {
            // Lượt 1: VietQR 30.000đ thành công (điện 0.35 kWh = 1.350đ, vật tư 4.000đ → vốn 5.350đ)
            new(day1, "CW-1", CarWashSessionStatus.HoanThanh, CarWashPaymentMethod.ChuyenKhoanQr, 30000m, 0, null, 180, 1, "Khoang 1", "Trạm A", "Rửa bọt", "Khách", null, 0.35m, 1350m, 4000m),
            // Lượt 2: Hỗn hợp tiền mặt 18.000đ + 12 điểm đã trừ (LedgerId = 55, vốn 5.350đ)
            new(day1, "CW-2", CarWashSessionStatus.HoanThanh, CarWashPaymentMethod.HonHopTienMat, 18000m, 12, 55, 180, 1, "Khoang 1", "Trạm A", "Rửa bọt", "0901234567", null, 0.35m, 1350m, 4000m),
            // Lượt 3: 100% điểm (50 điểm, LedgerId = 56, điện 0.50 kWh = 1.929đ, vật tư 5.000đ → vốn 6.929đ)
            new(day2, "CW-3", CarWashSessionStatus.HoanThanh, CarWashPaymentMethod.Diem, 0m, 50, 56, 300, 2, "Khoang 2", "Trạm A", "Rửa kỹ", "0909999999", null, 0.50m, 1929m, 5000m),
            // Lượt 4: Bật thử 30s (không cộng vào lượt khách)
            new(day2, "CW-4", CarWashSessionStatus.HoanThanh, CarWashPaymentMethod.BatThu, 0m, 0, null, 30, 2, "Khoang 2", "Trạm A", "Bật thử 30s", "Chủ trạm", null, 0m, 0m, 0m),
            // Lượt 5: Quá hạn thiết bị (KHÔNG cộng chi phí vì máy không chạy, tính vào lỗi)
            new(day2, "CW-5", CarWashSessionStatus.QuaHan, CarWashPaymentMethod.Diem, 0m, 50, null, 300, 1, "Khoang 1", "Trạm A", "Rửa kỹ", "0909999999", "Quá hạn", 0.50m, 1929m, 5000m),
            // Lượt 6: Khách mở QR rồi hủy (KHÔNG cộng chi phí, không tính lỗi thiết bị)
            new(day2, "CW-6", CarWashSessionStatus.DaHuy, CarWashPaymentMethod.ChuyenKhoanQr, 30000m, 0, null, 180, 1, "Khoang 1", "Trạm A", "Rửa bọt", "Khách", "Hủy", 0.35m, 1350m, 4000m),
        };

        var report = CarWashStats.Build(rows, day1.Date, day2.Date);
        Assert.Equal(3, report.TongLuotKhach);
        Assert.Equal(1, report.TongLuotBatThu);
        Assert.Equal(48000m, report.TongDoanhThu);
        Assert.Equal(18000m, report.DoanhThuTienMat);
        Assert.Equal(30000m, report.DoanhThuVietQr);
        Assert.Equal(62, report.TongDiemDaTru); // 12 + 50 (không tính lượt 5 bị quá hạn)
        Assert.Equal(1.20m, report.TongDienKwh); // 0.35 + 0.35 + 0.50 (không tính lượt 5 & 6)
        Assert.Equal(4629m, report.TongChiPhiDien); // 1350 + 1350 + 1929
        Assert.Equal(13000m, report.TongChiPhiVatTu); // 4000 + 4000 + 5000
        Assert.Equal(17629m, report.TongChiPhi);
        Assert.Equal(6929m, report.ChiPhiLuotDoiDiem); // chi phí tài trợ lượt đổi điểm #3
        Assert.Equal(30371m, report.LoiNhuanGop); // 48000 - 17629
        Assert.Equal(63.3, report.BienLoiNhuanPhanTram);
        Assert.Equal(1, report.SoLuotLoiHoacQuaHan);
        Assert.Equal(20.0, report.TyLeLoiPhanTram);
        Assert.Equal(2, report.TheoNgay.Count);
        Assert.Equal(2, report.TheoKhoang.Count);
        Assert.Equal(2, report.TheoGoi.Count);

        // Xuất file Excel hợp lệ (chữ ký ZIP 'PK')
        var xlsx = CarWashStats.ExportExcel(report, rows, "Trạm A");
        Assert.True(xlsx.Length > 1000);
        Assert.Equal((byte)'P', xlsx[0]);
        Assert.Equal((byte)'K', xlsx[1]);
    }

    [Fact]
    public async Task Session_snapshots_electricity_and_material_cost_independently_of_future_rate_changes()
    {
        await using (var db = _dbf.Create())
        {
            db.CarWashSettings.Add(new CarWashSetting
            {
                TenantId = TenantA, DonGiaDienVnd = 3858m, ChoPhepThanhToanHonHop = true, GiaTriMotDiemVnd = 1000,
            });
            db.CarWashPackages.Add(new CarWashPackage
            {
                Id = 5, TenantId = TenantA, TenGoi = "Gói có giá vốn", ThoiLuongGiay = 180,
                GiaTien = 30000m, DienDuKienKwh = 0.4m, ChiPhiVatTuVnd = 4500m, DangMo = true,
            });
            await db.SaveChangesAsync();
        }

        await BringBayAOnlineAsync();
        var start = await _service.StartPaidAtCounterAsync(TenantA, BayA, packageId: 5,
            laChuyenKhoan: false, customerPhone: null, dungDiemHonHop: false, nguoiThu: "Chủ trạm");
        Assert.True(start.Ok, start.Error);

        // Sau đó chủ trạm tăng đơn giá điện lên 5.000đ/kWh — lượt cũ PHẢI giữ nguyên chi phí đã chụp.
        await using (var db = _dbf.Create())
        {
            var set = await db.CarWashSettings.SingleAsync(x => x.TenantId == TenantA);
            set.DonGiaDienVnd = 5000m;
            await db.SaveChangesAsync();

            var s = await db.CarWashSessions.SingleAsync(x => x.MaLuot == start.MaLuot);
            Assert.Equal(0.4m, s.DienDuKienKwh);
            Assert.Equal(3858m, s.DonGiaDienVnd);
            Assert.Equal(1543m, s.ChiPhiDienVnd); // Round(0.4 * 3858) = 1543
            Assert.Equal(4500m, s.ChiPhiVatTuVnd);
            Assert.Equal(6043m, s.TongChiPhiVnd);
        }
    }

    private sealed class FakeChargingStats(decimal kwh) : ICustomerChargingStats
    {
        public Task<decimal> GetRecentChargedKwhAsync(int customerId, int tenantId, DateTime since, CancellationToken ct = default) =>
            Task.FromResult(kwh);
    }

    [Fact]
    public void Promo_rules_cover_all_four_types_and_pick_best_without_stacking()
    {
        var pkg = new CarWashPackage { Id = 1, TenGoi = "Rửa bọt", GiaTien = 30000m, SoDiem = 30 };
        var now = new DateTime(2026, 12, 10, 12, 30, 0); // 12:30 (trong khung giờ vàng)

        var promos = new List<CarWashPromotion>
        {
            new() { Id = 1, Ten = "5 tặng 1", Loai = CarWashPromoType.TichLuotMienPhi, KieuGiam = CarWashDiscountType.MienPhi, SoLuotYeuCau = 5, ChuKyTichLuot = CarWashPromoCycle.ThangDuongLich, DangBat = true },
            new() { Id = 2, Ten = "Giờ vàng -20%", Loai = CarWashPromoType.KhungGioVang, KieuGiam = CarWashDiscountType.PhanTram, GiaTriGiam = 20, TuGio = new TimeOnly(11, 0), DenGio = new TimeOnly(14, 0), DangBat = true },
            new() { Id = 3, Ten = "Lần đầu -50%", Loai = CarWashPromoType.KhachLanDau, KieuGiam = CarWashDiscountType.PhanTram, GiaTriGiam = 50, DangBat = true },
            new() { Id = 4, Ten = "Combo Sạc -10k", Loai = CarWashPromoType.ComboSacRua, KieuGiam = CarWashDiscountType.SoTienCoDinh, GiaTriGiam = 10000m, SacToiThieuKwh = 20m, SacTrongSoGio = 24, DangBat = true },
        };

        // 1. Khách lần đầu (0 lượt cũ) trong giờ vàng → tự chọn Lần đầu -50% (15.000đ) tốt hơn Giờ vàng -20% (6.000đ)
        var ctxFirst = new CarWashCustomerPromoContext { CustomerId = 1, TongLuotHoanThanhTruocDay = 0 };
        var evFirst = CarWashPromoRules.EvaluateBest(promos, pkg, 10, ctxFirst, now);
        Assert.Equal(3, evFirst.PromotionId);
        Assert.Equal(15000m, evFirst.GiaSauGiam);
        Assert.Equal(15, evFirst.DiemSauGiam);

        // 2. Khách đã rửa 5 lượt trong tháng → tự chọn 5 tặng 1 (MIỄN PHÍ 100%, ưu tiên hơn Combo & Giờ vàng)
        var ctx5 = new CarWashCustomerPromoContext
        {
            CustomerId = 1,
            TongLuotHoanThanhTruocDay = 5,
            LuotTraPhiThangNay = 5,
            KwhSacTheoSoGio = new() { [24] = 35m },
        };
        var evFree = CarWashPromoRules.EvaluateBest(promos, pkg, 10, ctx5, now);
        Assert.True(evFree.MienPhiHoanToan);
        Assert.Equal(1, evFree.PromotionId);
        Assert.Equal(0m, evFree.GiaSauGiam);

        // 3. Sau khi đã dùng 1 lượt miễn phí trong tháng → tiến độ quay về 0/5, chuyển sang chọn Combo Sạc -10k (tốt hơn Giờ vàng -6k)
        var ctxAfterFree = new CarWashCustomerPromoContext
        {
            CustomerId = 1,
            TongLuotHoanThanhTruocDay = 6,
            LuotTraPhiThangNay = 5,
            LuotMienPhiDaDungThangNay = new() { [1] = 1 },
            KwhSacTheoSoGio = new() { [24] = 25m },
        };
        var evCombo = CarWashPromoRules.EvaluateBest(promos, pkg, 10, ctxAfterFree, now);
        Assert.False(evCombo.MienPhiHoanToan);
        Assert.Equal(4, evCombo.PromotionId);
        Assert.Equal(20000m, evCombo.GiaSauGiam);

        // 4. Khung giờ xuyên nửa đêm (21:00 → 06:00)
        Assert.True(CarWashPromoRules.IsInTimeWindow(new TimeOnly(23, 30), new TimeOnly(21, 0), new TimeOnly(6, 0)));
        Assert.True(CarWashPromoRules.IsInTimeWindow(new TimeOnly(5, 0), new TimeOnly(21, 0), new TimeOnly(6, 0)));
        Assert.False(CarWashPromoRules.IsInTimeWindow(new TimeOnly(12, 0), new TimeOnly(21, 0), new TimeOnly(6, 0)));
    }

    [Fact]
    public async Task Five_washes_in_month_grants_one_free_wash_and_cannot_double_claim()
    {
        var now = _clock.GetLocalNow().DateTime;
        await using (var db = _dbf.Create())
        {
            db.CarWashPromotions.Add(new CarWashPromotion
            {
                Id = 10, TenantId = TenantA, Ten = "Rửa 5 tặng 1 tháng này",
                Loai = CarWashPromoType.TichLuotMienPhi, KieuGiam = CarWashDiscountType.MienPhi,
                SoLuotYeuCau = 5, ChuKyTichLuot = CarWashPromoCycle.ThangDuongLich, DangBat = true,
            });
            // Tạo sẵn 5 lượt hoàn thành trong tháng này cho khách
            for (var i = 1; i <= 5; i++)
            {
                db.CarWashSessions.Add(new CarWashSession
                {
                    TenantId = TenantA, StationId = StationA, BayId = BayA, PackageId = PackageA,
                    CustomerId = CustomerId, MaLuot = $"CW-HIST-{i}", TenGoi = "Rửa nhanh",
                    HinhThucThanhToan = CarWashPaymentMethod.TienMat, SoTien = 30000m,
                    ThoiLuongGiay = 180, TrangThai = CarWashSessionStatus.HoanThanh,
                    TaoLuc = new DateTime(now.Year, now.Month, 1).AddHours(i),
                    HetHanLenhLuc = now, HetHanGiuDiemLuc = now,
                });
            }
            await db.SaveChangesAsync();
        }

        await BringBayAOnlineAsync();

        // Kích hoạt lượt miễn phí thành công (0đ, 0 điểm, máy nhận START ngay)
        var free = await _service.StartFreePromoAsync(CustomerId, TenantA, BayA, PackageA);
        Assert.True(free.Ok, free.Error);

        var ack = await _service.HandleAckAsync(BayA, free.MaLuot, ok: true, reason: null);
        Assert.True(ack.Allow);
        Assert.True(await _service.HandleDoneAsync(BayA, free.MaLuot, ok: true, reason: null));

        // Thử bấm miễn phí lần 2 ngay sau đó → BỊ TỪ CHỐI vì đã dùng hết lượt miễn phí trong chu kỳ 5 lần
        var secondFree = await _service.StartFreePromoAsync(CustomerId, TenantA, BayA, PackageA);
        Assert.False(secondFree.Ok);
        Assert.Contains("chưa đủ điều kiện", secondFree.Error);
    }

    [Fact]
    public async Task Combo_charging_promo_applies_discount_on_vietqr_request()
    {
        await using (var db = _dbf.Create())
        {
            db.CarWashPackages.Add(new CarWashPackage
            {
                Id = 6, TenantId = TenantA, TenGoi = "Rửa bọt tuyết", ThoiLuongGiay = 180,
                GiaTien = 30000m, DangMo = true,
            });
            db.CarWashPromotions.Add(new CarWashPromotion
            {
                Id = 11, TenantId = TenantA, Ten = "Combo Sạc ≥ 20kWh giảm 10k",
                Loai = CarWashPromoType.ComboSacRua, KieuGiam = CarWashDiscountType.SoTienCoDinh,
                GiaTriGiam = 10000m, SacToiThieuKwh = 20m, SacTrongSoGio = 24, DangBat = true,
            });
            await db.SaveChangesAsync();
        }

        var svcWithCharge = new CarWashService(_dbf, _wallet, _dispatcher, _options, _clock,
            NullLogger<CarWashService>.Instance, new FakeChargingStats(kwh: 28.5m));
        await BringBayAOnlineAsync();

        var req = await svcWithCharge.CreatePaymentRequestAsync(CustomerId, TenantA, BayA, packageId: 6,
            dungDiemHonHop: false, soDiemMuonDung: null, dungChuyenKhoanQr: true);
        Assert.True(req.Ok, req.Error);

        await using var verifyDb = _dbf.Create();
        var s = await verifyDb.CarWashSessions.SingleAsync(x => x.MaLuot == req.MaLuot);
        Assert.Equal(20000m, s.SoTien); // 30.000 - 10.000
        Assert.Equal(10000m, s.SoTienGiam);
        Assert.Equal(11, s.PromotionId);
    }

    private async Task SetMachinesAsync(CarWashMachines khoang, CarWashMachines goi)
    {
        await using var db = _dbf.Create();
        (await db.CarWashBays.SingleAsync(b => b.Id == BayA)).ThietBi = khoang;
        (await db.CarWashPackages.SingleAsync(p => p.Id == PackageA)).ThietBi = goi;
        await db.SaveChangesAsync();
    }

    private const CarWashMachines DuMay =
        CarWashMachines.MayRua | CarWashMachines.BotTuyet | CarWashMachines.HutBui | CarWashMachines.DenKhoang;

    [Fact]
    public async Task Multi_machine_bay_sends_only_package_machines_plus_light_and_waits_for_button()
    {
        await _wallet.EarnAsync(CustomerId, TenantA, 100, SourceModule.Loyalty, "PHIEN-MAY-1");
        await SetMachinesAsync(DuMay, CarWashMachines.MayRua | CarWashMachines.BotTuyet);
        await _service.HandlePollAsync(BayA, "CW-A-01", null, "1.2.0");

        var start = await _service.StartByCustomerAsync(CustomerId, TenantA, BayA, PackageA);
        Assert.True(start.Ok, start.Error);

        var poll = await _service.HandlePollAsync(BayA, "CW-A-01", null, "1.2.0");
        Assert.Equal(IotPollCommandKind.Start, poll.Kind);
        Assert.Equal(1 + 2 + 8, poll.Outputs);
        Assert.True(poll.ChonBangNut);

        var status = await _service.GetCustomerSessionStatusAsync(TenantA, CustomerId, start.MaLuot!);
        Assert.Equal("Xịt nước · Bọt tuyết", status!.MayDuocChon);
    }

    [Fact]
    public async Task Single_machine_bay_keeps_starting_immediately_with_old_firmware()
    {
        await _wallet.EarnAsync(CustomerId, TenantA, 100, SourceModule.Loyalty, "PHIEN-MAY-2");
        await BringBayAOnlineAsync();
        Assert.True((await _service.StartByCustomerAsync(CustomerId, TenantA, BayA, PackageA)).Ok);

        var poll = await _service.HandlePollAsync(BayA, "CW-A-01", null, "1.0.0");
        Assert.Equal((1, false), (poll.Outputs, poll.ChonBangNut));
    }

    [Theory]
    [InlineData(CarWashMachines.MayRua, "1.2.0")] // khoang không có máy bọt
    [InlineData(DuMay, "1.1.0")]                  // chương trình cũ không hiểu lệnh nhiều máy
    public async Task Package_the_bay_cannot_serve_is_refused_before_charging(CarWashMachines khoang, string firmware)
    {
        await _wallet.EarnAsync(CustomerId, TenantA, 100, SourceModule.Loyalty, "PHIEN-MAY-3");
        await SetMachinesAsync(khoang, CarWashMachines.MayRua | CarWashMachines.BotTuyet);
        await _service.HandlePollAsync(BayA, "CW-A-01", null, firmware);

        Assert.False((await _service.StartByCustomerAsync(CustomerId, TenantA, BayA, PackageA)).Ok);
        Assert.Equal(100, await _wallet.GetAvailableAsync(CustomerId, TenantA));
        await using var db = _dbf.Create();
        Assert.Empty(await db.CarWashSessions.ToListAsync());
    }

    private async Task<string> StartMultiMachineWashAsync(string firmware)
    {
        await _wallet.EarnAsync(CustomerId, TenantA, 100, SourceModule.Loyalty, "PHIEN-CHON");
        await SetMachinesAsync(DuMay, CarWashMachines.MayRua | CarWashMachines.BotTuyet);
        await _service.HandlePollAsync(BayA, "CW-A-01", null, firmware);
        var start = await _service.StartByCustomerAsync(CustomerId, TenantA, BayA, PackageA);
        Assert.True(start.Ok, start.Error);
        Assert.True((await _service.HandleAckAsync(BayA, start.MaLuot, ok: true, reason: null)).Allow);
        return start.MaLuot!;
    }

    [Fact]
    public async Task Phone_selection_reaches_device_then_expires_and_status_shows_what_really_runs()
    {
        var ma = await StartMultiMachineWashAsync("1.3.0");
        Assert.Null((await _service.HandlePollAsync(BayA, "CW-A-01", null, "1.3.0")).SelectOutput);

        Assert.True((await _service.SelectMachineAsync(TenantA, CustomerId, ma, CarWashMachines.BotTuyet)).Ok);
        var poll = await _service.HandlePollAsync(BayA, "CW-A-01", null, "1.3.0");
        Assert.Equal((2, 1, ma), (poll.SelectOutput, poll.SelectSeq, poll.SessionCode));

        await _service.HandlePollAsync(BayA, "CW-A-01", null, "1.3.0", default, ma, 2);
        Assert.Equal(CarWashMachines.BotTuyet, (await _service.GetCustomerSessionStatusAsync(TenantA, CustomerId, ma))!.MayDangChay);

        // Tạm dừng cũng là một lệnh có số thứ tự mới.
        Assert.True((await _service.SelectMachineAsync(TenantA, CustomerId, ma, CarWashMachines.None)).Ok);
        poll = await _service.HandlePollAsync(BayA, "CW-A-01", null, "1.3.0");
        Assert.Equal((0, 2), (poll.SelectOutput, poll.SelectSeq));

        // Lệnh cũ không được làm máy tự bật muộn.
        _clock.Advance(CarWashMachineRules.HanLenhChonMay);
        Assert.Null((await _service.HandlePollAsync(BayA, "CW-A-01", null, "1.3.0")).SelectOutput);
    }

    [Fact]
    public async Task Phone_selection_is_refused_for_other_people_other_machines_and_finished_washes()
    {
        var ma = await StartMultiMachineWashAsync("1.3.0");
        Assert.False((await _service.SelectMachineAsync(TenantA, null, ma, CarWashMachines.MayRua)).Ok);
        Assert.False((await _service.SelectMachineAsync(TenantA, CustomerId + 1, ma, CarWashMachines.MayRua)).Ok);
        Assert.False((await _service.SelectMachineAsync(TenantB, CustomerId, ma, CarWashMachines.MayRua)).Ok);
        Assert.False((await _service.SelectMachineAsync(TenantA, CustomerId, ma, CarWashMachines.HutBui)).Ok);
        Assert.False((await _service.SelectMachineAsync(TenantA, CustomerId, ma, CarWashMachines.DenKhoang)).Ok);
        Assert.False((await _service.SelectMachineAsync(TenantA, CustomerId, ma, CarWashMachines.MayRua | CarWashMachines.BotTuyet)).Ok);

        await _service.HandleDoneAsync(BayA, ma, ok: true, reason: null);
        Assert.False((await _service.SelectMachineAsync(TenantA, CustomerId, ma, CarWashMachines.MayRua)).Ok);
    }

    [Fact]
    public async Task Phone_selection_needs_new_firmware()
    {
        var ma = await StartMultiMachineWashAsync("1.2.0");
        Assert.False((await _service.GetCustomerSessionStatusAsync(TenantA, CustomerId, ma))!.ChonTrenDienThoai);
        Assert.False((await _service.SelectMachineAsync(TenantA, CustomerId, ma, CarWashMachines.MayRua)).Ok);
    }

    [Fact]
    public void CarWashStats_ranks_top_10_customers_and_tracks_promotions()
    {
        var day = new DateTime(2026, 12, 10, 10, 0, 0);
        var rows = new List<CarWashStatRow>();
        // 12 khách hàng có số lượt từ 1 đến 12 → Top 10 phải chứa đúng 10 người cao nhất (12..3)
        for (var c = 1; c <= 12; c++)
        {
            for (var w = 0; w < c; w++)
            {
                rows.Add(new CarWashStatRow(
                    day.AddMinutes(w), $"CW-{c}-{w}", CarWashSessionStatus.HoanThanh,
                    w == 5 ? CarWashPaymentMethod.KhuyenMaiMienPhi : CarWashPaymentMethod.ChuyenKhoanQr,
                    w == 5 ? 0m : 30000m, 0, null, 180, 1, "Khoang 1", "Trạm A", "Rửa bọt",
                    $"09000000{c:D2}", null, 0.35m, 1350m, 4000m,
                    CustomerId: c, CustomerPhone: $"09000000{c:D2}", CustomerName: $"Khách {c}", BienSo: $"49A-{c:D5}",
                    TenKhuyenMai: w == 5 ? "Rửa 5 tặng 1" : null, SoTienGiam: w == 5 ? 30000m : 0m));
            }
        }

        var report = CarWashStats.Build(rows, day.Date, day.Date);
        Assert.Equal(10, report.TopKhachHang.Count);
        Assert.Equal(12, report.TopKhachHang[0].CustomerId);
        Assert.Equal(12, report.TopKhachHang[0].SoLuot);
        Assert.Equal(1, report.TopKhachHang[0].SoLuotMienPhi);
        Assert.Equal(3, report.TopKhachHang[9].CustomerId);
        Assert.Single(report.TheoKhuyenMai);
        Assert.Equal(7, report.TheoKhuyenMai[0].SoLuotApDung); // khách 6..12 đều có lượt w==5
    }
}
