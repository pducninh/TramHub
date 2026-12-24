namespace TramHub.Core.Shared;

/// <summary>Dữ liệu thuộc về một chủ đầu tư — AppDbContext TỰ gắn bộ lọc theo chủ đầu tư cho MỌI bảng implement interface này.</summary>
public interface ITenantOwned
{
    int TenantId { get; set; }
}

/// <summary>Người đang thao tác thuộc chủ đầu tư nào.</summary>
public interface ITenantContext
{
    /// <summary>Chủ đầu tư của người đăng nhập; null với Super Admin hoặc khách chưa đăng nhập.</summary>
    int? TenantId { get; }

    /// <summary>Super Admin (chủ nền tảng) thấy dữ liệu mọi chủ đầu tư.</summary>
    bool IsSuperAdmin { get; }

    string? UserId { get; }
    string? UserName { get; }
}

public static class Roles
{
    public const string SuperAdmin = "SuperAdmin";
    public const string ChuDauTu = "ChuDauTu";
    public const string NhanVien = "NhanVien";

    /// <summary>Nhân viên / quản lý một quán tại trạm (có thể không phải người của chủ trạm): chỉ bán hàng cho quán được gán.</summary>
    public const string NhanVienQuan = "NhanVienQuan";

    public static readonly string[] All = { SuperAdmin, ChuDauTu, NhanVien, NhanVienQuan };

    public static string Label(string role) => role switch
    {
        SuperAdmin => "Quản trị nền tảng",
        ChuDauTu => "Chủ đầu tư",
        NhanVien => "Nhân viên",
        NhanVienQuan => "Nhân viên quán",
        _ => role
    };
}

/// <summary>Ngữ cảnh cố định — dùng cho tác vụ nền, seed và test.</summary>
public sealed class FixedTenantContext : ITenantContext
{
    public FixedTenantContext(int? tenantId, bool isSuperAdmin = false, string? userId = null, string? userName = null)
    {
        TenantId = tenantId;
        IsSuperAdmin = isSuperAdmin;
        UserId = userId;
        UserName = userName;
    }

    public int? TenantId { get; }
    public bool IsSuperAdmin { get; }
    public string? UserId { get; }
    public string? UserName { get; }
}
