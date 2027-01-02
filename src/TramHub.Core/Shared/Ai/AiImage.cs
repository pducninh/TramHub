namespace TramHub.Core.Shared;

/// <summary>
/// Một lượt AI tạo ảnh của chủ đầu tư — dùng để tính hạn mức tháng (mỗi ảnh nền tảng đều phải trả tiền).
/// Lượt lỗi (không ra ảnh) thì xóa dòng, không tính.
/// </summary>
public class AiImageUsage : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public DateTime TaoLuc { get; set; } = DateTime.Now;

    /// <summary>Tạo ảnh cho việc gì (VD tên món).</summary>
    public string Viec { get; set; } = string.Empty;
}

/// <summary>Hạn mức AI tạo ảnh (mục cấu hình "Ai").</summary>
public sealed class AiImageOptions
{
    public const int MacDinh = 50;

    /// <summary>Số ảnh AI mỗi trạm được tạo trong một tháng (Ai:AnhMoiTramThang). 0 = tắt.</summary>
    public int AnhMoiTramThang { get; set; } = MacDinh;
}

/// <summary>Model tạo ảnh theo nhà cung cấp. Khóa chỉ dùng tạo ảnh khi Super Admin khai <see cref="AiKey.ModelTaoAnh"/>.</summary>
public static class AiImageModels
{
    public static bool Supports(AiProvider p) =>
        p is AiProvider.Gemini or AiProvider.OpenAi or AiProvider.OpenRouter or AiProvider.CustomOpenAi;

    public static string Suggested(AiProvider p) => p switch
    {
        AiProvider.Gemini => "gemini-nano-banana-3",
        AiProvider.OpenAi => "gpt-image-2.6-flare",
        AiProvider.OpenRouter => "bytedance-seed/seedream-4.5",
        _ => "",
    };
}
