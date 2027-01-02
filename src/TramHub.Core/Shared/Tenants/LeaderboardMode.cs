namespace TramHub.Core.Shared;

/// <summary>Chủ đầu tư có mở bảng xếp hạng khách sạc nhiều không (giá trị lưu CSDL).</summary>
public enum LeaderboardMode
{
    Tat = 0,
    /// <summary>Không tính tài xế trong danh sách khách doanh nghiệp — họ chạy dịch vụ nên luôn đứng đầu.</summary>
    KhongDoiXe = 1,
    TatCa = 2,
}
