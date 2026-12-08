using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Anthropic;
using Anthropic.Models.Beta.Messages;
using EVStation.Core.Claims;
using EVStation.Core.Entities;

namespace EVStation.Infrastructure.Ai;

/// <summary>Một nhà cung cấp AI đọc ảnh. Trả về chuỗi JSON theo <see cref="ReceiptPrompt.Schema"/>.</summary>
public interface IAiVisionProvider
{
    AiProvider Provider { get; }
    Task<string> ExtractJsonAsync(string apiKey, string model, byte[] image, string mime, CancellationToken ct);
    Task<string> PingAsync(string apiKey, string model, CancellationToken ct);
}

public static class AiDefaults
{
    public static string Model(AiProvider p) => p switch
    {
        AiProvider.Gemini => "gemini-2.5-flash",
        AiProvider.OpenAi => "gpt-4.1-mini",
        AiProvider.Anthropic => "claude-opus-5-5",
        _ => "",
    };

    public static string Label(AiProvider p) => p switch
    {
        AiProvider.Gemini => "Google Gemini",
        AiProvider.OpenAi => "OpenAI",
        AiProvider.Anthropic => "Anthropic Claude",
        _ => p.ToString(),
    };

    /// <summary>Câu lệnh đầy đủ (kèm danh sách khóa JSON cho nhà cung cấp không nhận lược đồ).</summary>
    public static string FullPrompt =>
        ReceiptPrompt.Instruction + "\nChỉ trả về một đối tượng JSON với đúng các khóa: " +
        "la_phieu_sac, trang_thai, ngay, gio_cam, gio_rut, dia_chi, ma_dich_vu, so_kwh, tong_tien, tong_thanh_toan.";
}

public sealed class AiProviderException : Exception
{
    public AiProviderException(string message) : base(message) { }
}

public sealed class GeminiVisionProvider : IAiVisionProvider
{
    private readonly HttpClient _http;
    public GeminiVisionProvider(HttpClient http) => _http = http;
    public AiProvider Provider => AiProvider.Gemini;

    public Task<string> ExtractJsonAsync(string apiKey, string model, byte[] image, string mime, CancellationToken ct) =>
        CallAsync(apiKey, model, new object[]
        {
            new { text = AiDefaults.FullPrompt },
            new { inline_data = new { mime_type = mime, data = Convert.ToBase64String(image) } },
        }, json: true, ct);

    public Task<string> PingAsync(string apiKey, string model, CancellationToken ct) =>
        CallAsync(apiKey, model, new object[] { new { text = "Trả lời đúng một từ: OK" } }, json: false, ct);

    private async Task<string> CallAsync(string apiKey, string model, object[] parts, bool json, CancellationToken ct)
    {
        var url = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent";
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Headers.Add("x-goog-api-key", apiKey);
        req.Content = JsonContent.Create(new
        {
            contents = new[] { new { role = "user", parts } },
            generationConfig = json
                ? (object)new { responseMimeType = "application/json", temperature = 0 }
                : new { temperature = 0 },
        });
        using var res = await _http.SendAsync(req, ct);
        var body = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode) throw new AiProviderException($"Gemini HTTP {(int)res.StatusCode}: {Short(body)}");
        var node = JsonNode.Parse(body);
        var text = node?["candidates"]?[0]?["content"]?["parts"]?[0]?["text"]?.GetValue<string>();
        return text ?? throw new AiProviderException("Gemini không trả nội dung: " + Short(body));
    }

    internal static string Short(string s) => s.Length > 300 ? s[..300] : s;
}

public sealed class OpenAiVisionProvider : IAiVisionProvider
{
    private readonly HttpClient _http;
    public OpenAiVisionProvider(HttpClient http) => _http = http;
    public AiProvider Provider => AiProvider.OpenAi;

    public Task<string> ExtractJsonAsync(string apiKey, string model, byte[] image, string mime, CancellationToken ct) =>
        CallAsync(apiKey, new
        {
            model,
            messages = new object[]
            {
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new { type = "text", text = ReceiptPrompt.Instruction },
                        new { type = "image_url", image_url = new { url = $"data:{mime};base64,{Convert.ToBase64String(image)}" } },
                    },
                },
            },
            response_format = new
            {
                type = "json_schema",
                json_schema = new { name = "phieu_sac", strict = true, schema = JsonNode.Parse(ReceiptPrompt.Schema) },
            },
        }, ct);

    public Task<string> PingAsync(string apiKey, string model, CancellationToken ct) =>
        CallAsync(apiKey, new { model, messages = new[] { new { role = "user", content = "Trả lời đúng một từ: OK" } } }, ct);

    private async Task<string> CallAsync(string apiKey, object payload, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/chat/completions");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var res = await _http.SendAsync(req, ct);
        var body = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode) throw new AiProviderException($"OpenAI HTTP {(int)res.StatusCode}: {GeminiVisionProvider.Short(body)}");
        var text = JsonNode.Parse(body)?["choices"]?[0]?["message"]?["content"]?.GetValue<string>();
        return text ?? throw new AiProviderException("OpenAI không trả nội dung.");
    }
}

/// <summary>Anthropic Claude qua SDK chính thức, structured output theo lược đồ phiếu sạc.</summary>
public sealed class AnthropicVisionProvider : IAiVisionProvider
{
    public AiProvider Provider => AiProvider.Anthropic;

    /// <summary>Các model hỗ trợ fallback phía máy chủ khi bị từ chối (bật mặc định).</summary>
    private static readonly HashSet<string> FallbackModels =
        new(StringComparer.OrdinalIgnoreCase) { "claude-fable-5-2", "claude-fable-5-1", "claude-opus-5-5", "claude-opus-5", "claude-sonnet-5-5" };

    private static readonly Dictionary<string, JsonElement> Schema =
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(ReceiptPrompt.Schema)!;

    public async Task<string> ExtractJsonAsync(string apiKey, string model, byte[] image, string mime, CancellationToken ct)
    {
        var content = new List<BetaContentBlockParam>
        {
            new BetaImageBlockParam { Source = new BetaBase64ImageSource { Data = Convert.ToBase64String(image), MediaType = MediaTypeOf(mime) } },
            new BetaTextBlockParam { Text = ReceiptPrompt.Instruction },
        };
        return await SendAsync(apiKey, model, content, structured: true, ct);
    }

    public Task<string> PingAsync(string apiKey, string model, CancellationToken ct) =>
        SendAsync(apiKey, model, new List<BetaContentBlockParam> { new BetaTextBlockParam { Text = "Trả lời đúng một từ: OK" } }, structured: false, ct);

    private static async Task<string> SendAsync(string apiKey, string model, List<BetaContentBlockParam> content, bool structured, CancellationToken ct)
    {
        var client = new AnthropicClient { ApiKey = apiKey };
        var useFallback = FallbackModels.Contains(model);
        var p = new MessageCreateParams
        {
            Model = model,
            MaxTokens = 8000,
            Messages = [new BetaUserMessageParam { Content = content }],
            OutputConfig = structured
                ? new BetaOutputConfig { Effort = Effort.Low, Format = new BetaJsonOutputFormat { Schema = Schema } }
                : new BetaOutputConfig { Effort = Effort.Low },
        };
        if (useFallback)
        {
            p = p with
            {
                Betas = ["server-side-fallback-2026-07-01"],
                Fallbacks = new Default(),
            };
        }

        BetaMessage resp = await client.Beta.Messages.Create(p, cancellationToken: ct);
        if (resp.StopReason == "refusal") throw new AiProviderException("Claude từ chối xử lý ảnh này.");
        var text = string.Concat(resp.Content.Select(b => b.TryPickText(out BetaTextBlock? t) ? t.Text : ""));
        return text.Length > 0 ? text : throw new AiProviderException("Claude không trả nội dung.");
    }

    private static MediaType MediaTypeOf(string mime) => mime switch
    {
        "image/png" => MediaType.ImagePng,
        "image/webp" => MediaType.ImageWebP,
        _ => MediaType.ImageJpeg,
    };
}


