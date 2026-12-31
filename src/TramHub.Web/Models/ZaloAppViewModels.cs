using TramHub.Core.CarWash;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.CarWash;

namespace TramHub.Web.Models;

/// <summary>Thông tin khung giao diện Zalo In-App Browser (dùng cho _LayoutZaloApp + Bottom Nav).</summary>
public sealed class ZaloAppShell
{
    public int TenantId { get; set; }
    public string TenantSlug { get; set; } = string.Empty;
    public string TenantName { get; set; } = string.Empty;
    public bool EnableLoyalty { get; set; }
    public bool EnablePos { get; set; }
    public bool EnableCarWashIoT { get; set; }
    /// <summary>Tab đang chọn: "tich-diem" | "rewards" | "carwash".</summary>
    public string ActiveTab { get; set; } = "tich-diem";
    public bool DaDangNhap { get; set; }
    /// <summary>Màu thương hiệu chủ đầu tư (đã qua BrandColor.Readable) — null = màu nền tảng.</summary>
    public string? MauThuongHieu { get; set; }

    public string UrlTichDiem => $"/s/{TenantSlug}";
    public string UrlRewards => $"/s/{TenantSlug}/rewards";
    public string UrlCarWash => $"/s/{TenantSlug}/carwash";
    public string UrlHuongDan => $"/huong-dan?t={TenantSlug}";

    public static ZaloAppShell From(Tenant t, string activeTab, bool daDangNhap) => new()
    {
        TenantId = t.Id,
        TenantSlug = t.Slug ?? string.Empty,
        TenantName = t.Ten,
        EnableLoyalty = TenantModules.IsAvailable(t, SourceModule.Loyalty),
        EnablePos = TenantModules.IsAvailable(t, SourceModule.Pos),
        EnableCarWashIoT = TenantModules.IsAvailable(t, SourceModule.CarWash),
        ActiveTab = activeTab,
        DaDangNhap = daDangNhap,
        MauThuongHieu = BrandColor.Readable(t.MauThuongHieu),
    };
}

public sealed class ZaloAppTichDiemViewModel
{
    public ZaloAppShell Shell { get; set; } = null!;
    public string? MaTram { get; set; }
    public string? TenTram { get; set; }
    public List<Station> TramHoatDong { get; set; } = new();
    public string? SoDienThoai { get; set; }
    public string? Loi { get; set; }
    public List<PointRateRule> KhungGioUuDai { get; set; } = new();
}

public sealed class ZaloAppRewardsViewModel
{
    public ZaloAppShell Shell { get; set; } = null!;
    public bool DaDangNhap { get; set; }
    /// <summary>Màu thương hiệu chủ đầu tư (đã qua BrandColor.Readable) — null = màu nền tảng.</summary>
    public string? MauThuongHieu { get; set; }
    public int? SoDu { get; set; }
    public string? SoDienThoai { get; set; }
    public List<Reward> Qua { get; set; } = new();

    /// <summary>Thực đơn đang bán (mọi trạm của chủ đầu tư).</summary>
    public List<TramHub.Core.Pos.PosProduct> Mon { get; set; } = new();
    /// <summary>Trạm nhận gọi món tại xe (link /goi-mon/{mã trạm}).</summary>
    public List<Station> TramGoiMon { get; set; } = new();
    public int GiaTriMotDiemVnd { get; set; } = 1000;
}

public sealed class ZaloAppCarWashViewModel
{
    public ZaloAppShell Shell { get; set; } = null!;
    public bool DaDangNhap { get; set; }
    /// <summary>Màu thương hiệu chủ đầu tư (đã qua BrandColor.Readable) — null = màu nền tảng.</summary>
    public string? MauThuongHieu { get; set; }
    public int? SoDu { get; set; }

    /// <summary>Tiền nạp trước còn dùng được (0 khi chưa đăng nhập).</summary>
    public decimal SoDuTien { get; set; }
    public bool ChoNapTien { get; set; }
    public List<Station> TramHoatDong { get; set; } = new();
    public List<CarWashBayView> Khoang { get; set; } = new();
    public List<CarWashPackage> Goi { get; set; } = new();
    public CarWashSetting Setting { get; set; } = new();
    public List<CarWashPromotion> KhuyenMaiDangBat { get; set; } = new();
    public List<CarWashStampProgress> TienDoTichLuot { get; set; } = new();
    public Dictionary<int, CarWashPromoEvaluation> UuDaiTheoGoi { get; set; } = new();
    public int? SelectedBayId { get; set; }
    public string? SelectedBayCode { get; set; }
    public CarWashSessionStatusDto? ActiveSession { get; set; }
    public string? ActiveVietQrDataUri { get; set; }
    public int HoldTimeoutSeconds { get; set; } = 8;
    public string? Loi { get; set; }
}
