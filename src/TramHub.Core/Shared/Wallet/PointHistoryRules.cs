namespace TramHub.Core.Shared.Wallet;

/// <summary>Câu chữ cho một dòng lịch sử điểm KHÁCH xem (không dùng ghi chú nội bộ của nhân viên).</summary>
public static class PointHistoryRules
{
    /// <summary>
    /// Khách không thấy <see cref="PointLedger.GhiChu"/>: lý do điều chỉnh là chữ nhân viên tự gõ cho nội bộ.
    /// </summary>
    public static string Title(PointLedger l)
    {
        switch (l.Loai)
        {
            case LedgerType.HetHan: return "Điểm hết hạn";
            case LedgerType.DieuChinh: return "Trạm điều chỉnh điểm";
        }
        var r = l.ReferenceId;
        return l.SourceModule switch
        {
            SourceModule.Loyalty when r.StartsWith("GT-") => "Thưởng giới thiệu bạn bè",
            SourceModule.Loyalty when r.StartsWith("KH-") => "Thưởng kích hoạt ví",
            SourceModule.Loyalty when r.StartsWith("ZL-") => "Thưởng liên kết Zalo",
            SourceModule.Loyalty => "Sạc xe",
            SourceModule.PartnerRedeem => l.SoDiem < 0 ? "Đổi quà" : "Hoàn điểm đổi quà",
            SourceModule.Pos when r.EndsWith("-HOAN") => "Hoàn điểm đơn hủy",
            SourceModule.Pos when r.EndsWith("-THU") => "Thu lại điểm đơn hủy",
            SourceModule.Pos => l.SoDiem < 0 ? "Trả bằng điểm khi mua hàng" : "Mua hàng",
            SourceModule.CarWash => l.SoDiem < 0 ? "Rửa xe" : "Hoàn điểm rửa xe",
            _ => l.SoDiem < 0 ? "Dùng điểm" : "Cộng điểm",
        };
    }

    /// <summary>Số hóa đơn bán hàng của bút toán ("…-HOAN" / "…-THU" bỏ đuôi); null nếu không phải bán hàng.</summary>
    public static string? SoHoaDon(PointLedger l)
    {
        if (l.SourceModule != SourceModule.Pos) return null;
        foreach (var duoi in new[] { "-HOAN", "-THU" })
            if (l.ReferenceId.EndsWith(duoi)) return l.ReferenceId[..^duoi.Length];
        return l.ReferenceId;
    }
}
