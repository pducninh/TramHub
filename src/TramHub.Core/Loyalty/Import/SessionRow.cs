namespace TramHub.Core.Loyalty;

/// <summary>Một dòng phiên sạc đọc từ file Excel chủ trạm xuất ra.</summary>
public sealed record SessionRow
{
    public required int RowNumber { get; init; }
    public required string MaPhien { get; init; }
    public string? Loai { get; init; }
    public required string MaTram { get; init; }
    public string? TenTram { get; init; }
    public string? Model { get; init; }
    public required DateTime BatDau { get; init; }
    public DateTime? Dung { get; init; }
    public DateTime? KetThuc { get; init; }
    public required decimal Kwh { get; init; }
    public bool ThieuKwh { get; init; }
    public decimal? TongTien { get; init; }
}

public sealed record RowIssue(int RowNumber, string Message);

public sealed record SessionPenaltyRow
{
    public required int RowNumber { get; init; }
    public required string MaPhien { get; init; }
    public required string MaTram { get; init; }
    public required decimal TienPhatQuaGio { get; init; }
}

public sealed class SessionParseResult
{
    public List<SessionRow> Rows { get; } = new();
    public List<SessionPenaltyRow> PhatQuaGioRows { get; } = new();
    public List<RowIssue> Errors { get; } = new();
    public List<RowIssue> Warnings { get; } = new();

    /// <summary>Lỗi cấp file (không tìm thấy tiêu đề, thiếu cột bắt buộc…) — không đọc được dòng nào.</summary>
    public string? FatalError { get; set; }
}
