using EVStation.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace EVStation.Infrastructure.Data;

/// <summary>
/// DbContext cấp hệ thống (thấy mọi chủ đầu tư) — CHỈ dùng cho luồng khách hàng không thuộc
/// chủ đầu tư nào (gửi phiếu, ví điểm, đổi quà). Mọi truy vấn phải tự lọc theo khách/trạm.
/// </summary>
public sealed class SystemDbFactory
{
    private readonly DbContextOptions<AppDbContext> _options;

    public SystemDbFactory(DbContextOptions<AppDbContext> options) => _options = options;

    public AppDbContext Create() => new(_options, new FixedTenantContext(null, isSuperAdmin: true, userName: "Hệ thống"));
}

/// <summary>Thư mục lưu tệp ngoài wwwroot (ảnh phiếu sạc…).</summary>
public sealed class StorageOptions
{
    public string Root { get; set; } = "App_Data";

    public string ReceiptsDir => Path.Combine(Root, "receipts");
    public string TempDir => Path.Combine(Root, "receipts", "tmp");

    /// <summary>Ảnh tạm của các lượt gửi bỏ dở (quá 2 giờ) — xóa cho gọn.</summary>
    public void CleanupTemp()
    {
        try
        {
            foreach (var f in new DirectoryInfo(TempDir).EnumerateFiles())
                if (f.LastWriteTime < DateTime.Now.AddHours(-2)) f.Delete();
        }
        catch { /* bỏ qua */ }
    }

    /// <summary>Đường dẫn tuyệt đối của tệp lưu theo đường dẫn tương đối (chặn ../).</summary>
    public string Resolve(string relative)
    {
        var full = Path.GetFullPath(Path.Combine(Root, relative));
        var root = Path.GetFullPath(Root);
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Đường dẫn tệp không hợp lệ.");
        return full;
    }
}
