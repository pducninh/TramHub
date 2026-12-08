using EVStation.Core.Loyalty;
using EVStation.Infrastructure.Shared.Ai;

namespace EVStation.Infrastructure.Loyalty;

public sealed class AiReadResult
{
    public bool Success { get; init; }
    public ReceiptData? Data { get; init; }
    public string? Json { get; init; }
    public string? Provider { get; init; }
    public string? Model { get; init; }

    /// <summary>Nền tảng chưa khai báo khóa AI nào đang bật.</summary>
    public bool NoKey { get; init; }
}

/// <summary>Đọc ảnh chụp màn hình phiên sạc thành <see cref="ReceiptData"/>.</summary>
public interface IReceiptReader
{
    Task<AiReadResult> ReadAsync(byte[] image, string mime, CancellationToken ct = default);
}

/// <summary>Đọc ảnh phiên sạc qua bộ gọi AI dùng chung (xoay vòng khóa ở nền tảng).</summary>
public sealed class ReceiptReader : IReceiptReader
{
    private readonly IAiVisionGateway _ai;

    public ReceiptReader(IAiVisionGateway ai) => _ai = ai;

    public async Task<AiReadResult> ReadAsync(byte[] image, string mime, CancellationToken ct = default)
    {
        var r = await _ai.ExtractAsync(ReceiptPrompt.AiTask, image, mime, json => ReceiptJson.Parse(json) != null, ct);
        if (r.NoKey) return new AiReadResult { NoKey = true };
        if (!r.Success || r.Json == null) return new AiReadResult { Success = false };
        return new AiReadResult { Success = true, Data = ReceiptJson.Parse(r.Json), Json = r.Json, Provider = r.Provider, Model = r.Model };
    }
}
