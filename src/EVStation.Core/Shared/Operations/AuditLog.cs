namespace EVStation.Core.Shared;

/// <summary>Nhật ký thao tác quản trị.</summary>
public class AuditLog
{
    public long Id { get; set; }
    public int? TenantId { get; set; }
    public string? UserId { get; set; }
    public string? UserName { get; set; }
    public string HanhDong { get; set; } = string.Empty;
    public string? ChiTiet { get; set; }
    public DateTime ThoiGian { get; set; } = DateTime.Now;
}

/// <summary>Đánh dấu tác vụ định kỳ đã chạy (mỗi khóa một lần / ngày) — khởi động lại máy chủ không chạy lặp.</summary>
public class ScheduledJobRun
{
    public long Id { get; set; }
    public string Khoa { get; set; } = string.Empty;
    public DateTime Ngay { get; set; }
    public DateTime ChayLuc { get; set; } = DateTime.Now;
    public string? KetQua { get; set; }
}

/// <summary>Kết quả nghiệp vụ: thành công kèm giá trị, hoặc câu báo lỗi tiếng Việt cho người dùng.</summary>
public sealed class ServiceResult<T>
{
    public T? Value { get; init; }
    public string? Error { get; init; }
    public bool Ok => Error == null;
    public static ServiceResult<T> Fail(string e) => new() { Error = e };
    public static ServiceResult<T> Success(T v) => new() { Value = v };
}
