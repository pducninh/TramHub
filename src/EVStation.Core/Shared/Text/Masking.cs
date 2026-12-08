namespace EVStation.Core.Shared.Text;

/// <summary>Che bớt thông tin cá nhân khi hiển thị cho người chưa xác minh.</summary>
public static class Masking
{
    /// <summary>"Nguyễn Văn An" → "Nguyễn V*** A***"; giữ nguyên họ, các phần sau chỉ còn chữ đầu.</summary>
    public static string Name(string? hoTen)
    {
        if (string.IsNullOrWhiteSpace(hoTen)) return "(chưa có tên)";
        var parts = hoTen.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 1) return parts[0][..1] + "***";
        return parts[0] + " " + string.Join(' ', parts.Skip(1).Select(p => p[..1] + "***"));
    }

    /// <summary>"0912345678" → "0912 *** 678".</summary>
    public static string Phone(string? phone) =>
        string.IsNullOrEmpty(phone) || phone.Length < 7 ? "***" : $"{phone[..4]} *** {phone[^3..]}";
}
