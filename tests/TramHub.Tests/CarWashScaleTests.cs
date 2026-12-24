using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using TramHub.Core.CarWash;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Iot;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.CarWash;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared;
using TramHub.Infrastructure.Shared.Wallet;

namespace TramHub.Tests;

/// <summary>
/// Chạy được hàng trăm tủ: bộ đệm hỏi lệnh (CarWashPollCache — trả lời "không có lệnh" từ bộ nhớ, ghi nhịp sống thưa,
/// lệnh mới KHÔNG bao giờ bị lỡ) và cập nhật chương trình ESP32 từ xa có chữ ký (CarWashFirmwareRules / Service).
/// </summary>
public class CarWashScaleTests : IDisposable
{
    // Mã khoang riêng: tín hiệu "khoang vừa đổi" dùng chung toàn tiến trình, các lớp test khác dùng khoang 1, 2…
    private const int TenantA = 1, StationA = 10, BayA = 7001, CustomerId = 100, PackageA = 1;
    private const string Device = "CW-SC-01";

    private readonly SystemDbFactory _dbf;
    private readonly TestClock _clock = new();
    private readonly CarWashOptions _options = new() { HoldTimeoutSeconds = 8, CommandTtlSeconds = 6, DeviceOnlineThresholdSeconds = 15 };
    private readonly CarWashPollCache _cache = new(TimeSpan.Zero);
    private readonly WalletService _wallet;
    private readonly CarWashService _service;
    private readonly string _secret = CarWashRules.GenerateDeviceSecret();
    private readonly string _storageRoot = Path.Combine(Path.GetTempPath(), "th-fw-" + Guid.NewGuid().ToString("N"));
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public CarWashScaleTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("carwash-scale-" + Guid.NewGuid())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _dbf = new SystemDbFactory(options);
        using (var db = _dbf.Create())
        {
            db.Tenants.Add(new Tenant { Id = TenantA, Ten = "Chủ A", Slug = "chu-sc", EnableLoyalty = true, EnableCarWashIoT = true });
            db.Stations.Add(new Station { Id = StationA, TenantId = TenantA, MaTram = "C.SCALE1", TenTram = "Trạm A" });
            db.Customers.Add(new Customer { Id = CustomerId, SoDienThoai = "0901112233" });
            db.CarWashBays.Add(new CarWashBay
            {
                Id = BayA, TenantId = TenantA, StationId = StationA, MaThietBi = Device, TenKhoang = "Khoang 1",
                DeviceSecretHash = CarWashRules.HashDeviceSecret(_secret), DangHoatDong = true,
            });
            db.CarWashPackages.Add(new CarWashPackage { Id = PackageA, TenantId = TenantA, TenGoi = "Rửa 3 phút", ThoiLuongGiay = 180, SoDiem = 50, DangMo = true });
            db.SaveChanges();
        }
        _wallet = new WalletService(_dbf, _clock);
        _service = new CarWashService(_dbf, _wallet, new HttpPollingCarWashDispatcher(_dbf, _clock, _options), _options, _clock,
            NullLogger<CarWashService>.Instance, pollCache: _cache);
        _options.FirmwarePublicKeyPem = _key.ExportSubjectPublicKeyInfoPem();
    }

    public void Dispose()
    {
        _key.Dispose();
        try { Directory.Delete(_storageRoot, true); } catch { /* thư mục tạm */ }
    }

    private DateTime Now => _clock.GetLocalNow().DateTime;
    private Task<IotPollResponse> PollAsync(string? fw = "1.5.0", string? otaError = null) =>
        _service.HandlePollAsync(BayA, Device, "10.0.0.5", fw, default, loiCapNhat: otaError);

    private async Task<CarWashBay> BayAsync()
    {
        await using var db = _dbf.Create();
        return await db.CarWashBays.AsNoTracking().SingleAsync(b => b.Id == BayA);
    }

    // ---------------- Bộ đệm hỏi lệnh ----------------

    [Fact]
    public async Task Idle_poll_is_remembered_and_a_new_start_is_never_missed()
    {
        Assert.Equal(IotPollCommandKind.Idle, (await PollAsync()).Kind);
        Assert.NotNull(_cache.IdlePollMs(BayA, Now)); // lượt sau trả lời từ bộ nhớ

        await _wallet.EarnAsync(CustomerId, TenantA, 100, SourceModule.Loyalty, "PHIEN-SC-1");
        var start = await _service.StartByCustomerAsync(CustomerId, TenantA, BayA, PackageA);
        Assert.True(start.Ok, start.Error);
        Assert.Null(_cache.IdlePollMs(BayA, Now)); // tạo lượt rửa → bộ đệm của khoang hết hiệu lực ngay

        var poll = await PollAsync();
        Assert.Equal(IotPollCommandKind.Start, poll.Kind);
        Assert.Equal(start.MaLuot, poll.SessionCode);
    }

    [Fact]
    public async Task Idle_mark_expires_by_time_and_is_skipped_while_washing()
    {
        await PollAsync();
        _clock.Advance(_options.IdleCache + TimeSpan.FromSeconds(1));
        Assert.Null(_cache.IdlePollMs(BayA, Now));

        // Tủ báo đang rửa (X-Wash-Session) → luôn đi đường đầy đủ, không đánh dấu nghỉ.
        await _service.HandlePollAsync(BayA, Device, null, "1.5.0", default, luotDangChay: "RX-KHONG-CO");
        Assert.Null(_cache.IdlePollMs(BayA, Now));
    }

    [Fact]
    public async Task Changing_the_bay_invalidates_cache_but_heartbeat_columns_do_not()
    {
        await PollAsync();
        var before = CarWashPollSignal.Version(BayA).Bay;

        await using (var db = _dbf.Create())
        {
            var bay = await db.CarWashBays.SingleAsync(b => b.Id == BayA);
            bay.LanCuoiOnline = Now; bay.IpGanNhat = "1.2.3.4"; bay.FirmwareVersion = "1.5.9"; bay.LoiCapNhat = "x";
            await db.SaveChangesAsync();
        }
        Assert.Equal(before, CarWashPollSignal.Version(BayA).Bay);
        Assert.NotNull(_cache.IdlePollMs(BayA, Now));

        await using (var db = _dbf.Create())
        {
            (await db.CarWashBays.SingleAsync(b => b.Id == BayA)).ThietBi = CarWashMachines.MayRua | CarWashMachines.BotTuyet;
            await db.SaveChangesAsync();
        }
        Assert.NotEqual(before, CarWashPollSignal.Version(BayA).Bay);
        Assert.Null(_cache.IdlePollMs(BayA, Now));
    }

    [Fact]
    public async Task Heartbeat_is_written_sparsely_but_bay_stays_online()
    {
        await PollAsync();
        var first = (await BayAsync()).LanCuoiOnline;
        Assert.NotNull(first);

        _clock.Advance(TimeSpan.FromSeconds(20));
        await PollAsync();
        Assert.Equal(first, (await BayAsync()).LanCuoiOnline); // chưa đủ 30 giây: không ghi CSDL

        // CSDL đã cũ hơn ngưỡng 15 giây nhưng tủ vẫn được coi là trực tuyến (mốc trong bộ nhớ) → bán lượt được.
        await _wallet.EarnAsync(CustomerId, TenantA, 100, SourceModule.Loyalty, "PHIEN-SC-2");
        var start = await _service.StartByCustomerAsync(CustomerId, TenantA, BayA, PackageA);
        Assert.True(start.Ok, start.Error);

        _clock.Advance(TimeSpan.FromSeconds(11));
        await PollAsync();
        Assert.Equal(Now, (await BayAsync()).LanCuoiOnline);
    }

    [Fact]
    public async Task New_firmware_version_and_ota_error_are_saved_at_once()
    {
        await PollAsync(otaError: "1.5.1:sig");
        Assert.Equal("1.5.1: sai chữ ký: tủ không tin bản này", (await BayAsync()).LoiCapNhat);

        _clock.Advance(TimeSpan.FromSeconds(2));
        await PollAsync(fw: "1.5.1");
        var bay = await BayAsync();
        Assert.Equal("1.5.1", bay.FirmwareVersion);
        Assert.Null(bay.LoiCapNhat); // đã lên bản mới: lỗi cũ xóa
    }

    [Fact]
    public async Task Cached_authentication_still_checks_key_and_sees_bay_disabled()
    {
        Assert.NotNull(await _service.AuthenticateDeviceAsync(Device, _secret));
        // (Không kiểm bản lưu còn trong bộ nhớ: test khác chạy song song sửa trạm / chủ đầu tư làm nó hết hiệu lực.)
        Assert.Null(await _service.AuthenticateDeviceAsync(Device, "sai-khoa"));

        await using (var db = _dbf.Create())
        {
            (await db.CarWashBays.SingleAsync(b => b.Id == BayA)).DangHoatDong = false;
            await db.SaveChangesAsync();
        }
        Assert.Null(await _service.AuthenticateDeviceAsync(Device, _secret));
    }

    // ---------------- Quy tắc cập nhật từ xa ----------------

    private static CarWashFirmware Fw(int id, string v, CarWashFirmwareStatus s, string? devices = null) =>
        new() { Id = id, PhienBan = v, TrangThai = s, MaThietBiThuNghiem = devices };

    [Fact]
    public void Offer_picks_newest_allowed_and_never_downgrades()
    {
        var list = new[]
        {
            Fw(1, "1.5.1", CarWashFirmwareStatus.PhatHanh),
            Fw(2, "1.6.0", CarWashFirmwareStatus.ThuNghiem, "CW-SC-09, cw-sc-01"),
            Fw(3, "1.7.0", CarWashFirmwareStatus.Nhap),
            Fw(4, "1.6.5", CarWashFirmwareStatus.Ngung),
        };
        Assert.Equal(2, CarWashFirmwareRules.Offer(list, "CW-SC-01", "1.5.0")?.Id); // tủ thử nghiệm nhận bản thử
        Assert.Equal(1, CarWashFirmwareRules.Offer(list, "CW-KHAC", "1.5.0")?.Id);  // tủ khác chỉ nhận bản phát hành
        Assert.Null(CarWashFirmwareRules.Offer(list, "CW-KHAC", "1.5.1"));          // đã mới nhất
        Assert.Null(CarWashFirmwareRules.Offer(list, "CW-KHAC", "1.9.0"));          // không hạ cấp
        Assert.Null(CarWashFirmwareRules.Offer(list, "CW-KHAC", "1.4.0"));          // bản cũ chưa biết tự cập nhật
        Assert.Null(CarWashFirmwareRules.Offer(list, "CW-KHAC", null));
    }

    [Fact]
    public void File_must_be_an_esp32_image_that_fits_the_ota_partition()
    {
        var ok = new byte[200_000]; ok[0] = CarWashFirmwareRules.MagicByte;
        Assert.Null(CarWashFirmwareRules.ValidateFile(ok));
        Assert.NotNull(CarWashFirmwareRules.ValidateFile(new byte[200_000]));            // sai byte đầu
        Assert.NotNull(CarWashFirmwareRules.ValidateFile([CarWashFirmwareRules.MagicByte])); // quá nhỏ
        var big = new byte[CarWashFirmwareRules.KichThuocToiDa + 1]; big[0] = CarWashFirmwareRules.MagicByte;
        Assert.NotNull(CarWashFirmwareRules.ValidateFile(big));
    }

    [Fact]
    public void Signature_is_checked_with_the_public_key()
    {
        var data = RandomNumberGenerator.GetBytes(1000);
        var sig = _key.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        Assert.True(CarWashFirmwareRules.VerifySignature(data, sig, _options.FirmwarePublicKeyPem));

        var tampered = (byte[])data.Clone(); tampered[10] ^= 1;
        Assert.False(CarWashFirmwareRules.VerifySignature(tampered, sig, _options.FirmwarePublicKeyPem));
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.False(CarWashFirmwareRules.VerifySignature(data, sig, other.ExportSubjectPublicKeyInfoPem()));
        Assert.False(CarWashFirmwareRules.VerifySignature(data, sig, null));
        Assert.False(CarWashFirmwareRules.VerifySignature(data, [1, 2, 3], _options.FirmwarePublicKeyPem));
    }

    [Fact]
    public void Signature_made_by_openssl_tool_is_accepted()
    {
        // Ký bằng tools/ky-chuong-trinh.ps1 (openssl dgst -sha256 -sign, khóa thử) trên nội dung "TramHub firmware".
        const string pub = "-----BEGIN PUBLIC KEY-----\n" +
            "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE+InzPuEF1/bKMFWO9XIPV3Abowa2\n" +
            "HUl0zLv3ZDT2LfxgQlAZ5+o/5TOYa85MSYC1GlPvK7lyjwsl/9WPLlNvgw==\n" +
            "-----END PUBLIC KEY-----\n";
        var sig = Convert.FromBase64String("MEUCIEJigVD93/PkWSsMenmZYw60KT71p4m8Jz83dRheWQN4AiEA8fm0XM3VyxlXbzs60rOewYEO8FW2X+autS3WcV9PAXA=");
        Assert.True(CarWashFirmwareRules.VerifySignature("TramHub firmware"u8.ToArray(), sig, pub));
    }

    // ---------------- Dịch vụ: tải lên → thử nghiệm → phát hành → tủ tải ----------------

    private CarWashFirmwareService FirmwareService() =>
        new(_dbf, new StorageOptions { Root = _storageRoot }, _options, _cache, _clock, NullLogger<CarWashFirmwareService>.Instance);

    private (byte[] Bin, byte[] Sig) SignedImage()
    {
        var bin = RandomNumberGenerator.GetBytes(100_000);
        bin[0] = CarWashFirmwareRules.MagicByte;
        return (bin, _key.SignData(bin, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));
    }

    [Fact]
    public async Task Upload_rejects_bad_signature_old_version_and_duplicates()
    {
        var svc = FirmwareService();
        var (bin, sig) = SignedImage();
        var wrong = (byte[])sig.Clone(); wrong[^1] ^= 1;

        Assert.NotNull((await svc.UploadAsync(bin, wrong, "1.5.1", null, "sa")).Error);
        Assert.NotNull((await svc.UploadAsync(bin, sig, "1.4.9", null, "sa")).Error);
        Assert.NotNull((await svc.UploadAsync(bin, sig, "abc", null, "sa")).Error);

        var (fw, error) = await svc.UploadAsync(bin, sig, "1.5.1", "Sửa lỗi", "sa");
        Assert.Null(error);
        Assert.Equal(CarWashFirmwareStatus.Nhap, fw!.TrangThai);
        Assert.Equal(CarWashFirmwareRules.Sha256Hex(bin), fw.Sha256);
        Assert.True(File.Exists(Path.Combine(_storageRoot, "firmware", fw.TenTep)));
        Assert.NotNull((await svc.UploadAsync(bin, sig, "1.5.1", null, "sa")).Error);
    }

    [Fact]
    public async Task Test_devices_get_the_offer_first_then_everyone_after_release()
    {
        var svc = FirmwareService();
        var (bin, sig) = SignedImage();
        var fw = (await svc.UploadAsync(bin, sig, "1.5.1", null, "sa")).Firmware!;

        Assert.Null(await svc.OfferAsync(Device, "1.5.0"));                       // chưa phát
        Assert.NotNull(await svc.SetStatusAsync(fw.Id, CarWashFirmwareStatus.ThuNghiem, " "));
        Assert.Null(await svc.SetStatusAsync(fw.Id, CarWashFirmwareStatus.ThuNghiem, Device.ToLowerInvariant()));

        var offer = await svc.OfferAsync(Device, "1.5.0");
        Assert.Equal(("1.5.1", bin.Length), (offer?.PhienBan, offer?.KichThuoc));
        Assert.Null(await svc.OfferAsync("CW-KHAC-01", "1.5.0"));
        Assert.NotNull(await svc.OpenForDeviceAsync(fw.Id, Device));
        Assert.Null(await svc.OpenForDeviceAsync(fw.Id, "CW-KHAC-01"));

        Assert.Null(await svc.SetStatusAsync(fw.Id, CarWashFirmwareStatus.PhatHanh, null));
        Assert.NotNull(await svc.OfferAsync("CW-KHAC-01", "1.5.0"));

        Assert.Null(await svc.SetStatusAsync(fw.Id, CarWashFirmwareStatus.Ngung, null));
        Assert.Null(await svc.OfferAsync("CW-KHAC-01", "1.5.0"));
        Assert.Null(await svc.OpenForDeviceAsync(fw.Id, Device));
    }

    [Fact]
    public async Task No_public_key_means_no_upload_and_no_offer()
    {
        _options.FirmwarePublicKeyPem = null;
        var svc = FirmwareService();
        var (bin, sig) = SignedImage();
        Assert.False(svc.Enabled);
        Assert.NotNull((await svc.UploadAsync(bin, sig, "1.5.1", null, "sa")).Error);
        Assert.Null(await svc.OfferAsync(Device, "1.5.0"));
    }
}
