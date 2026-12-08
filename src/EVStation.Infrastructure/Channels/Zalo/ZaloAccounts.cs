using EVStation.Core.Shared;
using EVStation.Core.Channels.Zalo;
using EVStation.Infrastructure.Data;
using EVStation.Infrastructure.Shared;
using Microsoft.EntityFrameworkCore;

namespace EVStation.Infrastructure.Channels.Zalo;

/// <summary>Liên kết Zalo ↔ khách hàng / tài khoản quản trị (chỉ qua đường đã xác minh).</summary>
public sealed class ZaloLinkService
{
    private readonly SystemDbFactory _dbf;

    public ZaloLinkService(SystemDbFactory dbf) => _dbf = dbf;

    /// <summary>Mã liên kết cho khách đã đăng nhập web hoặc tài khoản quản trị (mã cũ chưa dùng bị hủy).</summary>
    public async Task<string> CreateCodeAsync(int? customerId, string? userId)
    {
        if (customerId == null && userId == null) throw new ArgumentException("Thiếu chủ của mã liên kết.");
        await using var db = _dbf.Create();
        var now = DateTime.Now;
        var old = await db.ZaloLinkCodes
            .Where(x => x.DungLuc == null && (customerId != null ? x.CustomerId == customerId : x.UserId == userId))
            .ToListAsync();
        foreach (var o in old) o.HetHan = now;

        var code = LinkCodeRules.NewCode();
        while (await db.ZaloLinkCodes.AnyAsync(x => x.Ma == code && x.DungLuc == null && x.HetHan > now)) code = LinkCodeRules.NewCode();
        db.ZaloLinkCodes.Add(new ZaloLinkCode { Ma = code, CustomerId = customerId, UserId = userId, HetHan = now.Add(LinkCodeRules.Lifetime) });
        await db.SaveChangesAsync();
        return code;
    }

    /// <summary>Gắn Zalo vào khách (gỡ Zalo khác của cùng khách trên cùng OA). Không SaveChanges.</summary>
    public static async Task LinkCustomerAsync(AppDbContext db, ZaloFollower f, int customerId, CancellationToken ct = default)
    {
        var others = await db.ZaloFollowers.Where(x => x.ZaloOaId == f.ZaloOaId && x.CustomerId == customerId && x.Id != f.Id).ToListAsync(ct);
        foreach (var o in others) o.CustomerId = null;
        f.CustomerId = customerId;
        f.LienKetLuc = DateTime.Now;
        f.SoDienThoaiTam = null;
    }

    public static async Task LinkUserAsync(AppDbContext db, ZaloFollower f, string userId, CancellationToken ct = default)
    {
        var others = await db.ZaloFollowers.Where(x => x.ZaloOaId == f.ZaloOaId && x.UserId == userId && x.Id != f.Id).ToListAsync(ct);
        foreach (var o in others) o.UserId = null;
        f.UserId = userId;
        f.LienKetLuc = DateTime.Now;
    }

    /// <summary>Gỡ mọi liên kết Zalo của một tài khoản quản trị.</summary>
    public async Task<int> UnlinkUserAsync(string userId)
    {
        await using var db = _dbf.Create();
        var list = await db.ZaloFollowers.Where(x => x.UserId == userId).ToListAsync();
        foreach (var f in list) f.UserId = null;
        await db.SaveChangesAsync();
        return list.Count;
    }

    public async Task<int> UnlinkCustomerAsync(int customerId)
    {
        await using var db = _dbf.Create();
        var list = await db.ZaloFollowers.Where(x => x.CustomerId == customerId).ToListAsync();
        foreach (var f in list) f.CustomerId = null;
        await db.SaveChangesAsync();
        return list.Count;
    }

    /// <summary>Tên các OA đang liên kết (hiển thị trên trang tài khoản).</summary>
    public async Task<List<string>> LinkedOaNamesAsync(int? customerId, string? userId)
    {
        await using var db = _dbf.Create();
        return await db.ZaloFollowers.Where(x => customerId != null ? x.CustomerId == customerId : x.UserId == userId)
            .Select(x => x.ZaloOa!.Ten).Distinct().ToListAsync();
    }
}

/// <summary>Mã OTP 6 số gửi qua Zalo để khách đăng nhập / kích hoạt / đặt lại mật khẩu.</summary>
public sealed class OtpService
{
    private readonly SystemDbFactory _dbf;

    public OtpService(SystemDbFactory dbf) => _dbf = dbf;

    /// <summary>Cấp mã mới (mã cũ chưa dùng bị hủy). Không SaveChanges.</summary>
    public static async Task<ServiceResult<string>> IssueAsync(AppDbContext db, int customerId, CancellationToken ct = default)
    {
        var now = DateTime.Now;
        var recent = await db.CustomerOtps.Where(o => o.CustomerId == customerId && o.TaoLuc > now.AddHours(-1)).ToListAsync(ct);
        if (recent.Count >= OtpRules.MaxPerHour)
            return ServiceResult<string>.Fail("Bạn đã lấy mã quá nhiều lần trong 1 giờ. Vui lòng thử lại sau.");
        foreach (var o in recent.Where(o => o.DungLuc == null)) o.DungLuc = now;

        var code = OtpRules.NewCode();
        db.CustomerOtps.Add(new CustomerOtp
        {
            CustomerId = customerId,
            MaHash = CustomerAccountService.HashToken(customerId + ":" + code),
            HetHan = now.Add(OtpRules.Lifetime),
        });
        return ServiceResult<string>.Success(code);
    }

    public async Task<ServiceResult<Customer>> VerifyAsync(string phone, string? rawCode)
    {
        const string wrong = "Mã không đúng hoặc đã hết hạn. Vui lòng lấy mã mới.";
        var code = OtpRules.Normalize(rawCode);
        await using var db = _dbf.Create();
        var c = await db.Customers.FirstOrDefaultAsync(x => x.SoDienThoai == phone);
        if (c == null || code == null) return ServiceResult<Customer>.Fail(wrong);
        if (!c.DangHoatDong) return ServiceResult<Customer>.Fail("Tài khoản đang bị khóa. Vui lòng liên hệ nhân viên tại trạm.");

        var now = DateTime.Now;
        var otp = await db.CustomerOtps.Where(o => o.CustomerId == c.Id && o.DungLuc == null && o.HetHan > now)
            .OrderByDescending(o => o.Id).FirstOrDefaultAsync();
        if (otp == null) return ServiceResult<Customer>.Fail(wrong);

        if (otp.MaHash != CustomerAccountService.HashToken(c.Id + ":" + code))
        {
            otp.SoLanSai++;
            if (otp.SoLanSai >= OtpRules.MaxAttempts) otp.DungLuc = now; // sai quá nhiều → hủy mã
            await db.SaveChangesAsync();
            return ServiceResult<Customer>.Fail(wrong);
        }
        otp.DungLuc = now;
        await db.SaveChangesAsync();
        return ServiceResult<Customer>.Success(c);
    }
}

public enum OtpDeliveryResult
{
    /// <summary>Đã gửi mã qua Zalo.</summary>
    DaGui,

    /// <summary>Không gửi được (chưa liên kết / quá 7 ngày chưa nhắn OA / SĐT không có) — trang không nói rõ lý do.</summary>
    KhongGui,

    QuaGioiHan,
}

/// <summary>Trang đăng nhập bấm "Gửi mã qua Zalo": gửi tới Zalo đã liên kết, còn trong hạn tin tư vấn.</summary>
public sealed class ZaloOtpDelivery
{
    private readonly SystemDbFactory _dbf;
    private readonly ZaloSender _sender;
    private readonly ZaloOptions _options;

    public ZaloOtpDelivery(SystemDbFactory dbf, ZaloSender sender, ZaloOptions options)
    {
        _dbf = dbf;
        _sender = sender;
        _options = options;
    }

    public async Task<OtpDeliveryResult> SendAsync(string phone, CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var c = await db.Customers.FirstOrDefaultAsync(x => x.SoDienThoai == phone && x.DangHoatDong, ct);
        if (c == null) return OtpDeliveryResult.KhongGui;
        var now = DateTime.Now;
        var followers = await db.ZaloFollowers.Include(f => f.ZaloOa)
            .Where(f => f.CustomerId == c.Id && f.DangQuanTam && f.ZaloOa!.DangBat)
            .OrderByDescending(f => f.TuongTacCuoi).ToListAsync(ct);
        var target = followers.FirstOrDefault(f => ZaloWindow.CanSendFree(f.TuongTacCuoi, now));
        if (target == null) return OtpDeliveryResult.KhongGui;

        var issued = await OtpService.IssueAsync(db, c.Id, ct);
        if (!issued.Ok) return OtpDeliveryResult.QuaGioiHan;
        await db.SaveChangesAsync(ct);
        var r = await _sender.ReplyAsync(db, target.ZaloOa!, target, ZaloText.Otp(issued.Value!, _options.Url("/Khach/DangNhapOtp")), "otp", ct, ZaloText.OtpLog);
        return r.Ok ? OtpDeliveryResult.DaGui : OtpDeliveryResult.KhongGui;
    }
}
