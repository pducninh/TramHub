using TramHub.Core.Shared;

namespace TramHub.Core.Channels.Zalo;

/// <summary>Nhóm khách nhận chiến dịch.</summary>
public enum CampaignAudience
{
    /// <summary>Mọi khách có ví ở chủ đầu tư và đã liên kết Zalo OA.</summary>
    TatCa = 0,
    /// <summary>Khách không được cộng điểm trong 30 ngày qua (lâu chưa quay lại sạc).</summary>
    LauChuaQuayLai = 1,
    /// <summary>Khách có điểm sắp hết hạn trong 30 ngày (chỉ khi chủ đầu tư bật hạn điểm).</summary>
    SapHetHanDiem = 2,
    /// <summary>Khách hạng Vàng trở lên (điểm tích 12 tháng).</summary>
    HangCao = 3,
}

/// <summary>Chiến dịch nhắn tin chăm sóc khách qua Zalo OA (xếp hàng qua ZaloNotify, chỉ tới người còn trong hạn tin tư vấn).</summary>
public class ZaloCampaign : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public CampaignAudience DoiTuong { get; set; }
    public string NoiDung { get; set; } = string.Empty;
    public bool KemLinkDoiQua { get; set; }

    /// <summary>Số tin đã xếp hàng (khách trong nhóm, còn trong hạn 7 ngày).</summary>
    public int SoNguoiNhan { get; set; }

    /// <summary>Khách trong nhóm đã liên kết Zalo nhưng quá hạn tương tác — không gửi được.</summary>
    public int SoQuaHan { get; set; }

    public DateTime TaoLuc { get; set; } = DateTime.Now;
    public string? NguoiTao { get; set; }
}

public static class CampaignRules
{
    public const int MaxNoiDung = 400;
    public const int NgayLauChuaQuayLai = 30;

    public static string Label(CampaignAudience a) => a switch
    {
        CampaignAudience.TatCa => "Tất cả khách",
        CampaignAudience.LauChuaQuayLai => $"Lâu chưa quay lại (> {NgayLauChuaQuayLai} ngày)",
        CampaignAudience.SapHetHanDiem => "Có điểm sắp hết hạn",
        CampaignAudience.HangCao => "Hạng Vàng trở lên",
        _ => a.ToString(),
    };

    /// <summary>Mỗi chủ đầu tư tối đa một chiến dịch / ngày (tránh làm phiền khách, bị chặn OA).</summary>
    public static bool CanSend(DateTime? lanGuiCuoi, DateTime now) => lanGuiCuoi?.Date != now.Date;

    /// <summary>Tin gửi khách: biểu tượng chỉ loại tin ở đầu, link ở cuối (quy tắc 16).</summary>
    public static string Compose(string noiDung, string tenChuDauTu, string? link)
    {
        var body = noiDung.Trim();
        if (body.Length > MaxNoiDung) body = body[..MaxNoiDung];
        var text = $"📣 {tenChuDauTu}\n{body}";
        return string.IsNullOrEmpty(link) ? text : $"{text}\n👉 {link}";
    }
}
