using System.Security.Cryptography;
using System.Text;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Infrastructure.Shared;

/// <summary>Tài khoản khách: kích hoạt tại quầy, đăng nhập bằng SĐT + mật khẩu.</summary>
public sealed class CustomerAccountService
{
    public static readonly TimeSpan ActivationLifetime = TimeSpan.FromMinutes(10);
    private const int MaxFailed = 5;
    private readonly SystemDbFactory _dbf;
    private readonly PasswordHasher<Customer> _hasher = new();

    public CustomerAccountService(SystemDbFactory dbf) => _dbf = dbf;

    public static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    /// <summary>Nhân viên cấp mã kích hoạt một lần (hiện QR/link cho khách). Trả mã thô.</summary>
    public static string IssueActivation(Customer c)
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        c.KichHoatTokenHash = HashToken(token);
        c.KichHoatHetHan = DateTime.Now.Add(ActivationLifetime);
        return token;
    }

    /// <summary>Cấp mã đặt mật khẩu cho khách đã xác minh qua OTP Zalo (kích hoạt / quên mật khẩu).</summary>
    public async Task<string?> IssueActivationAsync(int customerId)
    {
        await using var db = _dbf.Create();
        var c = await db.Customers.FirstOrDefaultAsync(x => x.Id == customerId && x.DangHoatDong);
        if (c == null) return null;
        var token = IssueActivation(c);
        await db.SaveChangesAsync();
        return token;
    }

    public async Task<Customer?> FindByActivationAsync(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        var hash = HashToken(token);
        await using var db = _dbf.Create();
        var c = await db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.KichHoatTokenHash == hash);
        return c != null && c.KichHoatHetHan > DateTime.Now && c.DangHoatDong ? c : null;
    }

    public async Task<ServiceResult<Customer>> ActivateAsync(string token, string password)
    {
        if (password.Length < 8 || !password.Any(char.IsDigit))
            return ServiceResult<Customer>.Fail("Mật khẩu phải có ít nhất 8 ký tự và có chữ số.");
        var hash = HashToken(token);
        await using var db = _dbf.Create();
        var c = await db.Customers.FirstOrDefaultAsync(x => x.KichHoatTokenHash == hash);
        if (c == null || c.KichHoatHetHan <= DateTime.Now || !c.DangHoatDong)
            return ServiceResult<Customer>.Fail("Mã kích hoạt đã hết hạn. Vui lòng nhờ nhân viên tại trạm cấp lại.");
        c.MatKhauHash = _hasher.HashPassword(c, password);
        c.KichHoatLuc ??= DateTime.Now;
        c.KichHoatTokenHash = null;
        c.KichHoatHetHan = null;
        c.SoLanSaiMatKhau = 0;
        c.KhoaDen = null;
        c.BaoMatStamp = Guid.NewGuid().ToString("N");
        await db.SaveChangesAsync();
        return ServiceResult<Customer>.Success(c);
    }

    /// <summary>Thưởng chào mừng khi khách kích hoạt ví (null = không thưởng). Lỗi không chặn việc kích hoạt.</summary>
    public async Task<Wallet.WelcomeBonus.Granted?> GrantActivationBonusAsync(int customerId)
    {
        await using var db = _dbf.Create();
        return await Wallet.WelcomeBonus.GrantAsync(db, customerId, WelcomeBonusKind.KichHoat, DateTime.Now);
    }

    public async Task<ServiceResult<Customer>> LoginAsync(string phone, string password)
    {
        const string wrong = "Số điện thoại hoặc mật khẩu không đúng.";
        await using var db = _dbf.Create();
        var c = await db.Customers.FirstOrDefaultAsync(x => x.SoDienThoai == phone);
        if (c == null) return ServiceResult<Customer>.Fail(wrong);
        if (!c.DangHoatDong) return ServiceResult<Customer>.Fail("Tài khoản đang bị khóa. Vui lòng liên hệ nhân viên tại trạm.");
        if (!c.DaKichHoat)
            return ServiceResult<Customer>.Fail("Tài khoản chưa có mật khẩu. Bấm \"Đăng nhập bằng mã Zalo\" bên dưới, hoặc nhờ nhân viên tại trạm bấm \"Kích hoạt\" để đặt mật khẩu.");
        if (c.KhoaDen > DateTime.Now)
            return ServiceResult<Customer>.Fail("Nhập sai quá nhiều lần. Vui lòng thử lại sau 10 phút.");

        if (_hasher.VerifyHashedPassword(c, c.MatKhauHash!, password) == PasswordVerificationResult.Failed)
        {
            c.SoLanSaiMatKhau++;
            if (c.SoLanSaiMatKhau >= MaxFailed)
            {
                c.KhoaDen = DateTime.Now.AddMinutes(10);
                c.SoLanSaiMatKhau = 0;
            }
            await db.SaveChangesAsync();
            return ServiceResult<Customer>.Fail(wrong);
        }
        c.SoLanSaiMatKhau = 0;
        c.KhoaDen = null;
        await db.SaveChangesAsync();
        return ServiceResult<Customer>.Success(c);
    }

    public async Task<bool> StampValidAsync(int customerId, string? stamp)
    {
        await using var db = _dbf.Create();
        return await db.Customers.AnyAsync(c => c.Id == customerId && c.DangHoatDong && c.BaoMatStamp == stamp);
    }
}
