using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Anthropic;
using Anthropic.Models.Beta.Messages;
using TramHub.Core.Shared;

namespace TramHub.Infrastructure.Shared.Ai;

/// <summary>Một nhà cung cấp AI đọc ảnh. Trả về chuỗi JSON theo lược đồ của <see cref="AiVisionTask"/> (do module định nghĩa).</summary>
public interface IAiVisionProvider
{
    bool CanHandle(AiProvider provider);
    Task<string> ExtractJsonAsync(string apiKey, string model, AiVisionTask task, byte[] image, string mime, AiProvider provider, string? baseUrl, CancellationToken ct);
    Task<string> PingAsync(string apiKey, string model, AiProvider provider, string? baseUrl, CancellationToken ct);
}

public static class AiDefaults
{
    public static string Model(AiProvider p) => p switch
    {
        AiProvider.Gemini => "gemini-2.5-flash",
        AiProvider.OpenAi => "gpt-4.1-mini",
        AiProvider.Anthropic => "claude-opus-5-5",
        AiProvider.OpenRouter => "google/gemini-2.5-flash",
        AiProvider.Groq => "meta-llama/llama-4-scout-17b-16e-instruct",
        AiProvider.CustomOpenAi => "gpt-4o-mini",
        _ => "",
    };

    public static string? BaseUrl(AiProvider p) => p switch
    {
        AiProvider.OpenAi => "https://api.openai.com/v1",
        AiProvider.OpenRouter => "https://openrouter.ai/api/v1",
        AiProvider.Groq => "https://api.groq.com/openai/v1",
        AiProvider.CustomOpenAi => "http://localhost:11434/v1",
        _ => null,
    };

    public static bool UsesBaseUrl(AiProvider p) =>
        p is AiProvider.OpenAi or AiProvider.OpenRouter or AiProvider.Groq or AiProvider.CustomOpenAi;

    public static string Label(AiProvider p) => p switch
    {
        AiProvider.Gemini => "Google Gemini",
        AiProvider.OpenAi => "OpenAI",
        AiProvider.Anthropic => "Anthropic Claude",
        AiProvider.OpenRouter => "OpenRouter (đa model)",
        AiProvider.Groq => "Groq (Llama Vision)",
        AiProvider.CustomOpenAi => "OpenAI-Compatible (Ollama / LiteLLM / Proxy)",
        _ => p.ToString(),
    };
}

public sealed class AiProviderException : Exception
{
    public int? HttpStatus { get; }
    public bool IsQuotaOrRateLimit { get; }

    public AiProviderException(string message, int? httpStatus = null) : base(message)
    {
        HttpStatus = httpStatus;
        IsQuotaOrRateLimit = httpStatus == 429
            || message.Contains("RESOURCE_EXHAUSTED", StringComparison.OrdinalIgnoreCase)
            || message.Contains("rate_limit", StringComparison.OrdinalIgnoreCase)
            || message.Contains("insufficient_quota", StringComparison.OrdinalIgnoreCase)
            || message.Contains("quota", StringComparison.OrdinalIgnoreCase);
    }
}

public sealed class GeminiVisionProvider : IAiVisionProvider
{
    private readonly HttpClient _http;
    public GeminiVisionProvider(HttpClient http) => _http = http;
    public bool CanHandle(AiProvider provider) => provider == AiProvider.Gemini;

    public Task<string> ExtractJsonAsync(string apiKey, string model, AiVisionTask task, byte[] image, string mime, AiProvider provider, string? baseUrl, CancellationToken ct) =>
        CallAsync(apiKey, model, new object[]
        {
            new { text = task.InstructionWithKeys },
            new { inline_data = new { mime_type = mime, data = Convert.ToBase64String(image) } },
        }, json: true, ct);

    public Task<string> PingAsync(string apiKey, string model, AiProvider provider, string? baseUrl, CancellationToken ct) =>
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
        if (!res.IsSuccessStatusCode) throw new AiProviderException($"Gemini HTTP {(int)res.StatusCode}: {Short(body)}", (int)res.StatusCode);
        var node = JsonNode.Parse(body);
        var text = node?["candidates"]?[0]?["content"]?["parts"]?[0]?["text"]?.GetValue<string>();
        return text != null ? StripJsonFence(text) : throw new AiProviderException("Gemini không trả nội dung: " + Short(body));
    }

    internal static string Short(string s) => s.Length > 300 ? s[..300] : s;

    internal static string StripJsonFence(string text)
    {
        var t = text.Trim();
        if (!t.StartsWith("```")) return t;
        var nl = t.IndexOf('\n');
        if (nl >= 0) t = t[(nl + 1)..];
        if (t.EndsWith("```")) t = t[..^3];
        return t.Trim();
    }
}

/// <summary>
/// Nhà cung cấp chuẩn OpenAI-Compatible: OpenAI, OpenRouter, Groq và CustomOpenAI (Ollama / vLLM / LiteLLM / Proxy).
/// Học theo OpenAiCompatibleProviderAdapter của SchoolManager AiHub.
/// </summary>
public sealed class OpenAiVisionProvider : IAiVisionProvider
{
    private readonly HttpClient _http;
    public OpenAiVisionProvider(HttpClient http) => _http = http;

    public bool CanHandle(AiProvider provider) => AiDefaults.UsesBaseUrl(provider);

    public Task<string> ExtractJsonAsync(string apiKey, string model, AiVisionTask task, byte[] image, string mime, AiProvider provider, string? baseUrl, CancellationToken ct)
    {
        var instruction = provider == AiProvider.OpenAi ? task.Instruction : task.InstructionWithKeys;
        object responseFormat = provider == AiProvider.OpenAi
            ? new { type = "json_schema", json_schema = new { name = task.Name, strict = true, schema = JsonNode.Parse(task.JsonSchema) } }
            : new { type = "json_object" };

        return CallAsync(apiKey, provider, baseUrl, new
        {
            model,
            temperature = 0,
            messages = new object[]
            {
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new { type = "text", text = instruction },
                        new { type = "image_url", image_url = new { url = $"data:{mime};base64,{Convert.ToBase64String(image)}" } },
                    },
                },
            },
            response_format = responseFormat,
        }, ct);
    }

    public Task<string> PingAsync(string apiKey, string model, AiProvider provider, string? baseUrl, CancellationToken ct) =>
        CallAsync(apiKey, provider, baseUrl, new { model, messages = new[] { new { role = "user", content = "Trả lời đúng một từ: OK" } } }, ct);

    private async Task<string> CallAsync(string apiKey, AiProvider provider, string? baseUrl, object payload, CancellationToken ct)
    {
        var endpoint = ResolveEndpoint(provider, baseUrl);
        using var req = new HttpRequestMessage(HttpMethod.Post, endpoint);
        if (!string.IsNullOrWhiteSpace(apiKey))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var res = await _http.SendAsync(req, ct);
        var body = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode)
            throw new AiProviderException($"{provider} HTTP {(int)res.StatusCode}: {GeminiVisionProvider.Short(body)}", (int)res.StatusCode);
        var text = JsonNode.Parse(body)?["choices"]?[0]?["message"]?["content"]?.GetValue<string>();
        return text != null ? GeminiVisionProvider.StripJsonFence(text) : throw new AiProviderException($"{provider} không trả nội dung.");
    }

    private static string ResolveEndpoint(AiProvider provider, string? baseUrl)
    {
        var raw = (string.IsNullOrWhiteSpace(baseUrl) ? AiDefaults.BaseUrl(provider) : baseUrl)!.Trim().TrimEnd('/');
        return raw.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase) ? raw : $"{raw}/chat/completions";
    }
}

/// <summary>Anthropic Claude qua SDK chính thức, structured output theo lược đồ của việc cần đọc.</summary>
public sealed class AnthropicVisionProvider : IAiVisionProvider
{
    public bool CanHandle(AiProvider provider) => provider == AiProvider.Anthropic;

    /// <summary>Các model hỗ trợ fallback phía máy chủ khi bị từ chối (bật mặc định).</summary>
    private static readonly HashSet<string> FallbackModels =
        new(StringComparer.OrdinalIgnoreCase) { "claude-fable-5-2", "claude-fable-5-1", "claude-opus-5-5", "claude-opus-5", "claude-sonnet-5-5" };

    public async Task<string> ExtractJsonAsync(string apiKey, string model, AiVisionTask task, byte[] image, string mime, AiProvider provider, string? baseUrl, CancellationToken ct)
    {
        var content = new List<BetaContentBlockParam>
        {
            new BetaImageBlockParam { Source = new BetaBase64ImageSource { Data = Convert.ToBase64String(image), MediaType = MediaTypeOf(mime) } },
            new BetaTextBlockParam { Text = task.Instruction },
        };
        var schema = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(task.JsonSchema)!;
        return await SendAsync(apiKey, model, content, schema, ct);
    }

    public Task<string> PingAsync(string apiKey, string model, AiProvider provider, string? baseUrl, CancellationToken ct) =>
        SendAsync(apiKey, model, new List<BetaContentBlockParam> { new BetaTextBlockParam { Text = "Trả lời đúng một từ: OK" } }, schema: null, ct);

    private static async Task<string> SendAsync(string apiKey, string model, List<BetaContentBlockParam> content, Dictionary<string, JsonElement>? schema, CancellationToken ct)
    {
        var client = new AnthropicClient { ApiKey = apiKey };
        var useFallback = FallbackModels.Contains(model);
        var p = new MessageCreateParams
        {
            Model = model,
            MaxTokens = 8000,
            Messages = [new BetaUserMessageParam { Content = content }],
            OutputConfig = schema != null
                ? new BetaOutputConfig { Effort = Effort.Low, Format = new BetaJsonOutputFormat { Schema = schema } }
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
        return text.Length > 0 ? GeminiVisionProvider.StripJsonFence(text) : throw new AiProviderException("Claude không trả nội dung.");
    }

    private static MediaType MediaTypeOf(string mime) => mime switch
    {
        "image/png" => MediaType.ImagePng,
        "image/webp" => MediaType.ImageWebP,
        _ => MediaType.ImageJpeg,
    };
}
