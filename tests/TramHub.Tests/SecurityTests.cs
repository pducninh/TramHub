using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using TramHub.Core.Channels.Zalo;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Security;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Data.Security;
using TramHub.Infrastructure.Shared;
using TramHub.Infrastructure.Shared.Wallet;

namespace TramHub.Tests;

/// <summary>Rà soát bảo mật trước khi bán: chống chiếm ví khách chéo chủ đầu tư, đường dẫn lưu trữ.</summary>
public class SecurityTests
{
    private readonly SystemDbFactory _dbf;
    private const int ChuA = 1, ChuB = 2, Khach = 7;

    public SecurityTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _dbf = new SystemDbFactory(options);
        using var db = _dbf.Create();
        db.Tenants.AddRange(new Tenant { Id = ChuA, Ten = "A" }, new Tenant { Id = ChuB, Ten = "B" });
        db.Customers.Add(new Customer { Id = Khach, SoDienThoai = "0911111111" });
        db.SaveChanges();
    }

    private void Earn(int tenant, string reference)
    {
        using var db = _dbf.Create();
        WalletLedger.Add(db, tenant, Khach, LedgerType.Cong, 10, SourceModule.Loyalty, reference, null, null, DateTime.Now);
        db.SaveChanges();
    }

    [Fact]
    public async Task Staff_may_reset_only_customers_who_use_no_other_tenant()
    {
        Earn(ChuA, "P-A-1");
        await using (var db = _dbf.Create())
        {
            Assert.False(await StaffCustomerReset.UsedByOtherTenantAsync(db, Khach, ChuA));
            Assert.True(await StaffCustomerReset.UsedByOtherTenantAsync(db, Khach, ChuB));
        }

        // Khách sang chủ đầu tư B tích điểm → nhân viên A KHÔNG còn được đặt mật khẩu (sẽ chiếm được ví ở B).
        Earn(ChuB, "P-B-1");
        await using (var db = _dbf.Create())
            Assert.True(await StaffCustomerReset.UsedByOtherTenantAsync(db, Khach, ChuA));
    }

    [Fact]
    public async Task Password_change_notice_goes_once_per_linked_oa()
    {
        // A dùng OA chung, B có OA riêng; khách liên kết cả hai → 2 tin (không lặp ở OA chung), chủ đầu tư C không có điểm → không gửi.
        Earn(ChuA, "P-A-1");
        Earn(ChuB, "P-B-1");
        await using (var db = _dbf.Create())
        {
            db.ZaloOas.AddRange(
                new ZaloOa { Id = 10, TenantId = null, Ten = "OA chung", OaId = "10", AppId = "1", DangBat = true },
                new ZaloOa { Id = 20, TenantId = ChuB, Ten = "OA B", OaId = "20", AppId = "2", DangBat = true });
            db.ZaloFollowers.AddRange(
                new ZaloFollower { ZaloOaId = 10, ZaloUserId = "u-chung", CustomerId = Khach, TuongTacCuoi = DateTime.Now },
                new ZaloFollower { ZaloOaId = 20, ZaloUserId = "u-b", CustomerId = Khach, TuongTacCuoi = DateTime.Now });
            await db.SaveChangesAsync();
        }

        await using (var db = _dbf.Create())
        {
            var text = ZaloText.PasswordChanged(new DateTime(2026, 12, 15, 14, 5, 0), "https://x/Khach/DangNhapOtp?datLai=true");
            Assert.Equal(2, await ZaloSecurityNotice.PasswordChangedAsync(db, Khach, text));
            await db.SaveChangesAsync();
            Assert.Contains("14:05 15/12", text);
            Assert.EndsWith("datLai=true", text);
        }
        await using (var db = _dbf.Create())
        {
            var rows = await db.ZaloOutbounds.Where(o => o.Loai == ZaloKinds.BaoMat).ToListAsync();
            Assert.Equal(2, rows.Count);
            Assert.All(rows, r => Assert.Equal(Khach, r.CustomerId));
            Assert.Equal([ChuA, ChuB], rows.Select(r => r.TenantId!.Value).Order().ToArray());
        }
    }

    [Fact]
    public async Task Customer_erasure_removes_identity_but_keeps_ledger()
    {
        Earn(ChuA, "P-A-1");
        await using (var db = _dbf.Create())
        {
            var c = await db.Customers.SingleAsync(x => x.Id == Khach);
            c.HoTen = "Nguyễn Văn A";
            c.BienSo = "51K12345";
            c.MatKhauHash = "hash";
            c.KichHoatLuc = DateTime.Now;
            db.CustomerVehicles.Add(new CustomerVehicle { CustomerId = Khach, BienSo = "51K12345" });
            db.CarWashSessions.Add(new TramHub.Core.CarWash.CarWashSession { TenantId = ChuA, StationId = 1, BayId = 1, CustomerId = Khach, MaLuot = "RX1", GhiChu = "51K-123.45" });
            db.StationReviews.Add(new StationReview { TenantId = ChuA, StationId = 1, CustomerId = Khach, SoSao = 5, NhanXet = "Tốt" });
            db.ZaloOas.Add(new ZaloOa { Id = 10, TenantId = null, Ten = "OA chung", OaId = "10", AppId = "1", DangBat = true });
            db.ZaloFollowers.Add(new ZaloFollower { ZaloOaId = 10, ZaloUserId = "u1", CustomerId = Khach, SoDienThoaiTam = "0911111111", LienKetLuc = DateTime.Now });
            await db.SaveChangesAsync();
        }

        var storage = new StorageOptions { Root = Path.Combine(Path.GetTempPath(), "th-erase-" + Guid.NewGuid().ToString("N")) };
        await using (var db = _dbf.Create())
            Assert.Empty(await CustomerErasure.EraseAsync(db, storage, Khach, DateTime.Now));

        await using (var db = _dbf.Create())
        {
            var c = await db.Customers.SingleAsync(x => x.Id == Khach);
            Assert.Equal("X" + Khach, c.SoDienThoai);
            Assert.Null(TramHub.Core.Shared.Text.TextNormalizer.Phone(c.SoDienThoai)); // không ai đăng nhập được bằng số này
            Assert.Null(c.HoTen);
            Assert.Null(c.BienSo);
            Assert.False(c.DaKichHoat);
            Assert.False(c.DangHoatDong);
            Assert.Empty(db.CustomerVehicles.Where(v => v.CustomerId == Khach));
            Assert.All(await db.CarWashSessions.ToListAsync(), s => Assert.Null(s.GhiChu));
            Assert.Empty(db.StationReviews.Where(r => r.CustomerId == Khach));
            var f = await db.ZaloFollowers.SingleAsync();
            Assert.Null(f.CustomerId);
            Assert.Null(f.SoDienThoaiTam);
            Assert.Equal(1, await db.PointLedgers.CountAsync(l => l.CustomerId == Khach)); // sổ cái giữ nguyên
            // Số thật được dùng lại cho khách mới.
            Assert.False(await db.Customers.AnyAsync(x => x.SoDienThoai == "0911111111"));
        }

        await using (var db = _dbf.Create())
            Assert.Empty(await CustomerErasure.EraseAsync(db, storage, Khach, DateTime.Now)); // gọi lại không lỗi
    }

    [Fact]
    public void Two_factor_codes_and_keys()
    {
        Assert.Equal("123456", TwoFactorRules.NormalizeCode(" 123 456 "));
        Assert.Equal("123456", TwoFactorRules.NormalizeCode("123-456"));
        Assert.Null(TwoFactorRules.NormalizeCode("12345"));
        Assert.Null(TwoFactorRules.NormalizeCode("12345a"));
        Assert.Null(TwoFactorRules.NormalizeCode(null));

        Assert.Equal("ABCDE-12345", TwoFactorRules.NormalizeRecoveryCode("abcde12345"));
        Assert.Equal("ABCDE-12345", TwoFactorRules.NormalizeRecoveryCode(" abcde-12345 "));
        Assert.Null(TwoFactorRules.NormalizeRecoveryCode("abc"));
        Assert.Null(TwoFactorRules.NormalizeRecoveryCode("abcde_12345"));

        Assert.Equal("abcd efgh ij", TwoFactorRules.FormatKey("ABCDEFGHIJ"));
        Assert.Equal("otpauth://totp/Tram%20Hub:0900000000?secret=ABCD&issuer=Tram%20Hub&digits=6",
            TwoFactorRules.AuthenticatorUri("Tram Hub", "0900000000", "AB CD"));

        Assert.True(TwoFactorRules.Required(laSuperAdmin: true, laChuDauTu: false, batBuocSuperAdmin: true, batBuocChuDauTu: false));
        Assert.False(TwoFactorRules.Required(laSuperAdmin: true, laChuDauTu: false, batBuocSuperAdmin: false, batBuocChuDauTu: true));
        Assert.True(TwoFactorRules.Required(laSuperAdmin: false, laChuDauTu: true, batBuocSuperAdmin: false, batBuocChuDauTu: true));
        Assert.False(TwoFactorRules.Required(laSuperAdmin: false, laChuDauTu: false, batBuocSuperAdmin: true, batBuocChuDauTu: true));
    }

    [Fact]
    public void Storage_resolve_blocks_traversal_and_sibling_folders()
    {
        var root = Path.Combine(Path.GetTempPath(), "th-sec-" + Guid.NewGuid().ToString("N"), "App_Data");
        var s = new StorageOptions { Root = root };
        Assert.StartsWith(root, s.Resolve(Path.Combine("receipts", "1", "a.jpg")));
        Assert.Throws<InvalidOperationException>(() => s.Resolve(Path.Combine("..", "x.txt")));
        Assert.Throws<InvalidOperationException>(() => s.Resolve(Path.Combine("..", "App_Data2", "x.jpg")));
    }
}
