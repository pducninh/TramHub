using TramHub.Core.Shared;
using TramHub.Core.Shared.Text;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared.Billing;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Web.Infrastructure;

public sealed class NewTenantRequest
{
    public required string Ten { get; init; }
    public string? Slug { get; init; }
    public required string NguoiLienHe { get; init; }
    public required string SoDienThoai { get; init; }
    public required string MatKhau { get; init; }
    public string? Email { get; init; }
    public string? DiaChi { get; init; }
    public bool EnableLoyalty { get; init; } = true;
    public bool EnablePos { get; init; }
    public bool EnableCarWashIoT { get; init; }
    public bool TuDangKy { get; init; }
    public int? GioiThieuBoiId { get; init; }
    public int? DaiLyId { get; init; }
}

/// <summary>Lỗi gắn với một ô nhập (Field = tên thuộc tính; rỗng = lỗi chung).</summary>
public sealed record ProvisionError(string Field, string Message);

/// <summary>
/// Tạo chủ đầu tư mới: bản ghi chủ đầu tư + gói dùng thử + tài khoản chủ đầu tư, tài khoản lỗi thì không tạo gì; bước sau lỗi thì xóa tài khoản vừa tạo.
/// Dùng chung cho Super Admin tạo tay và chủ trạm tự đăng ký.
/// </summary>
public sealed class TenantProvisioner
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly BillingService _billing;
    private readonly SystemDbFactory _dbf;

    public TenantProvisioner(AppDbContext db, UserManager<ApplicationUser> users, BillingService billing, SystemDbFactory dbf)
    {
        _dbf = dbf;
        _db = db;
        _users = users;
        _billing = billing;
    }

    public async Task<List<ProvisionError>> ValidateAsync(NewTenantRequest r)
    {
        var errors = new List<ProvisionError>();
        var phone = TextNormalizer.Phone(r.SoDienThoai);
        if (phone == null) errors.Add(new(nameof(r.SoDienThoai), "Số điện thoại không hợp lệ (10 số, bắt đầu bằng 0)."));
        else if (await _users.FindByNameAsync(phone) != null)
            errors.Add(new(nameof(r.SoDienThoai), "Số điện thoại này đã có tài khoản. Vui lòng đăng nhập hoặc dùng số khác."));
        if (string.IsNullOrWhiteSpace(r.MatKhau)) errors.Add(new(nameof(r.MatKhau), "Vui lòng đặt mật khẩu."));
        var slug = SlugOf(r);
        if (string.IsNullOrEmpty(slug))
            errors.Add(new(nameof(r.Slug), "Đường dẫn ngắn chỉ gồm chữ thường, số và dấu gạch ngang."));
        else if (!r.TuDangKy && await _db.Tenants.IgnoreQueryFilters().AnyAsync(x => x.Slug == slug))
            errors.Add(new(nameof(r.Slug), $"Đường dẫn \"{slug}\" đã được chủ đầu tư khác sử dụng."));
        return errors;
    }

    private static string? SlugOf(NewTenantRequest r) => TextNormalizer.Slug(string.IsNullOrWhiteSpace(r.Slug) ? r.Ten : r.Slug);

    /// <summary>Tự đăng ký: đường dẫn trùng thì tự thêm hậu tố -2, -3… (chủ trạm không phải nghĩ đường dẫn).</summary>
    private async Task<string> UniqueSlugAsync(string slug)
    {
        if (!await _db.Tenants.IgnoreQueryFilters().AnyAsync(x => x.Slug == slug)) return slug;
        for (var i = 2; i < 1000; i++)
        {
            var s = $"{slug}-{i}";
            if (s.Length > 60) s = $"{slug[..Math.Max(1, 60 - i.ToString().Length - 1)]}-{i}";
            if (!await _db.Tenants.IgnoreQueryFilters().AnyAsync(x => x.Slug == s)) return s;
        }
        return $"{slug}-{Guid.NewGuid().ToString("N")[..6]}";
    }

    /// <summary>Gọi sau <see cref="ValidateAsync"/> không lỗi. Thành công → (chủ đầu tư, tài khoản chủ đầu tư).</summary>
    public async Task<ServiceResult<(Tenant Tenant, ApplicationUser Owner)>> CreateAsync(NewTenantRequest r, string nguoiTao)
    {
        var phone = TextNormalizer.Phone(r.SoDienThoai)!;
        var slug = SlugOf(r)!;
        if (r.TuDangKy) slug = await UniqueSlugAsync(slug);

        // 1. Tài khoản trước (lỗi hay gặp nhất: mật khẩu chưa đạt) — chưa gắn chủ đầu tư, chưa có vai trò.
        var owner = new ApplicationUser
        {
            UserName = phone,
            PhoneNumber = phone,
            Email = string.IsNullOrWhiteSpace(r.Email) ? null : r.Email.Trim(),
            HoTen = r.NguoiLienHe.Trim(),
        };
        var created = await _users.CreateAsync(owner, r.MatKhau);
        if (!created.Succeeded)
            return ServiceResult<(Tenant, ApplicationUser)>.Fail(string.Join(" ", created.Errors.Select(e => e.Description)));

        // 2. Chủ đầu tư + dùng thử trên CSDL hệ thống (người tự đăng ký chưa đăng nhập, không ghi được bảng thuộc chủ đầu tư).
        try
        {
            await using var sys = _dbf.Create();
            await using var tx = await sys.Database.BeginTransactionAsync();
            var tenant = new Tenant
            {
                Ten = r.Ten.Trim(),
                Slug = slug,
                NguoiLienHe = r.NguoiLienHe.Trim(),
                SoDienThoai = phone,
                Email = owner.Email,
                DiaChi = string.IsNullOrWhiteSpace(r.DiaChi) ? null : r.DiaChi.Trim(),
                EnableLoyalty = r.EnableLoyalty,
                EnablePos = r.EnablePos,
                EnableCarWashIoT = r.EnableCarWashIoT,
                TuDangKy = r.TuDangKy,
                GioiThieuBoiId = r.GioiThieuBoiId,
                DaiLyId = r.DaiLyId,
                DaiLyGanLuc = r.DaiLyId != null ? DateTime.Now : null,
            };
            sys.Tenants.Add(tenant);
            await sys.SaveChangesAsync();
            var trial = await _billing.StartTrialAsync(sys, tenant, nguoiTao);
            if (!trial.Ok)
            {
                await _users.DeleteAsync(owner);
                return ServiceResult<(Tenant, ApplicationUser)>.Fail(trial.Error!); // tx tự hoàn tác
            }
            await sys.SaveChangesAsync();
            await tx.CommitAsync();

            // 3. Gắn tài khoản vào chủ đầu tư.
            owner.TenantId = tenant.Id;
            await _users.UpdateAsync(owner);
            await _users.AddToRoleAsync(owner, Roles.ChuDauTu);
            return ServiceResult<(Tenant, ApplicationUser)>.Success((tenant, owner));
        }
        catch
        {
            await _users.DeleteAsync(owner);
            throw;
        }
    }
}
