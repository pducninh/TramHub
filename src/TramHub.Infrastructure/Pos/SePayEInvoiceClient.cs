using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using TramHub.Core.Pos;

namespace TramHub.Infrastructure.Pos;

/// <summary>Mã hóa client_secret hóa đơn điện tử trước khi lưu.</summary>
public sealed class EInvoiceSecretProtector
{
    private readonly IDataProtector _p;
    public EInvoiceSecretProtector(IDataProtectionProvider provider) => _p = provider.CreateProtector("TramHub.HoaDonDienTu.v1");
    public string Protect(string s) => _p.Protect(s);

    public string? Unprotect(string cipher)
    {
        try { return _p.Unprotect(cipher); }
        catch { return null; }
    }
}

public enum EInvoiceOutcome
{
    Ok = 0,
    /// <summary>SePay trả lời từ chối → chắc chắn chưa có hóa đơn từ lần gọi này.</summary>
    TuChoi = 1,
    /// <summary>404 — không có hóa đơn / yêu cầu này.</summary>
    KhongCo = 2,
    /// <summary>Chưa gửi được yêu cầu (chưa lấy được mã truy cập, quá tần suất) → thử lại an toàn.</summary>
    ChuaGui = 3,
    /// <summary>Đã gửi mà không có trả lời rõ ràng (mất mạng, lỗi máy chủ) → phải tra lại trước khi gửi nữa.</summary>
    KhongRo = 4,
}

public sealed record EInvoiceReply(EInvoiceOutcome KetQua, JsonElement Data = default, string? Ma = null, string? Loi = null)
{
    public bool Ok => KetQua == EInvoiceOutcome.Ok;
}

public sealed record EInvoiceTemplate(string MauSo, string KyHieu, string Ten);
public sealed record EInvoiceAccount(string Id, string NhaCungCap, bool DangDung, string? NgayDuyet, List<EInvoiceTemplate> Mau);

/// <summary>Gọi SePay eInvoice API v1 (tài liệu: developer.sepay.vn/vi/einvoice-api/v1). Địa chỉ đổi được ở mục <c>HoaDonDienTu</c> của appsettings.</summary>
public sealed class SePayEInvoiceClient
{
    public const string ClientName = "sepay-einvoice";
    private const string That = "https://einvoice-api.sepay.vn", Thu = "https://einvoice-api-sandbox.sepay.vn";
    /// <summary>Mã lỗi nghiệp vụ SePay trả kèm HTTP 500 — vẫn là từ chối rõ ràng, không phải lỗi máy chủ.</summary>
    private static readonly HashSet<string> TuChoi500 = ["QUOTA_HAS_BEEN_USERD_UP", "REGISTRATION_NOT_COMPLETE", "BILLING_IS_UNPAID", "REGISTRATION_NOT_TAX_APPROVED"];

    private readonly IHttpClientFactory _http;
    private readonly EInvoiceSecretProtector _secrets;
    private readonly string _that, _thu;
    private readonly ConcurrentDictionary<string, (string Token, DateTime Het)> _tokens = new();

    public SePayEInvoiceClient(IHttpClientFactory http, EInvoiceSecretProtector secrets, IConfiguration config)
    {
        _http = http;
        _secrets = secrets;
        _that = (config["HoaDonDienTu:ApiUrl"] is { Length: > 0 } a ? a : That).TrimEnd('/');
        _thu = (config["HoaDonDienTu:SandboxUrl"] is { Length: > 0 } b ? b : Thu).TrimEnd('/');
    }

    private string Base(PosEInvoiceConfig c) => c.ChayThu ? _thu : _that;

    public Task<EInvoiceReply> CreateAsync(PosEInvoiceConfig c, object body, CancellationToken ct) => SendAsync(c, HttpMethod.Post, "/v1/invoices/create", body, ct);
    public Task<EInvoiceReply> CheckAsync(PosEInvoiceConfig c, string maTheoDoi, CancellationToken ct) =>
        SendAsync(c, HttpMethod.Get, "/v1/invoices/create/check/" + Uri.EscapeDataString(maTheoDoi), null, ct);
    public Task<EInvoiceReply> FindAsync(PosEInvoiceConfig c, string soHoaDon, CancellationToken ct) =>
        SendAsync(c, HttpMethod.Get, "/v1/invoices/" + Uri.EscapeDataString(soHoaDon), null, ct);

    /// <summary>Tệp PDF của hóa đơn, null nếu SePay chưa có.</summary>
    public async Task<byte[]?> PdfAsync(PosEInvoiceConfig c, string maTheoDoi, CancellationToken ct)
    {
        var r = await SendAsync(c, HttpMethod.Get, $"/v1/invoices/{Uri.EscapeDataString(maTheoDoi)}/download?type=pdf", null, ct);
        if (!r.Ok || Str(r.Data, "content") is not { } b64) return null;
        try { return Convert.FromBase64String(b64); }
        catch (FormatException) { return null; }
    }

    /// <summary>Kiểm mã kết nối và lấy tài khoản hóa đơn kèm mẫu / ký hiệu đang dùng được.</summary>
    public async Task<(List<EInvoiceAccount> TaiKhoan, string? Loi)> AccountsAsync(PosEInvoiceConfig c, CancellationToken ct)
    {
        var r = await SendAsync(c, HttpMethod.Get, "/v1/provider-accounts?page=1&per_page=20", null, ct);
        if (!r.Ok) return ([], r.Loi);
        var kq = new List<EInvoiceAccount>();
        foreach (var x in Items(r.Data, "items"))
        {
            if (Str(x, "id") is not { } id) continue;
            var d = await SendAsync(c, HttpMethod.Get, "/v1/provider-accounts/" + Uri.EscapeDataString(id), null, ct);
            if (!d.Ok) return ([], d.Loi);
            kq.Add(new(id, Str(x, "provider") ?? "?", !x.TryGetProperty("active", out var on) || on.ValueKind != JsonValueKind.False, Str(x, "tax_authority_approved_date"),
                Items(d.Data, "templates").Where(m => Str(m, "template_code") != null && Str(m, "invoice_series") != null)
                    .Select(m => new EInvoiceTemplate(Str(m, "template_code")!, Str(m, "invoice_series")!, Str(m, "invoice_label") ?? Str(m, "invoice_series")!)).ToList()));
        }
        return (kq, kq.Count == 0 ? "Tài khoản SePay này chưa có nhà cung cấp hóa đơn nào. Đăng ký hóa đơn điện tử ở SePay trước." : null);
    }

    private async Task<EInvoiceReply> SendAsync(PosEInvoiceConfig c, HttpMethod method, string path, object? body, CancellationToken ct)
    {
        for (var lan = 0; ; lan++)
        {
            var (token, loi) = await TokenAsync(c, lan > 0, ct);
            if (token == null) return loi!;
            using var req = new HttpRequestMessage(method, Base(c) + path);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            // StringContent có sẵn Content-Length; JsonContent gửi theo khúc (chunked), có cổng không nhận.
            if (body != null) req.Content = new StringContent(JsonSerializer.Serialize(body, JsonSerializerOptions.Web), Encoding.UTF8, "application/json");
            var r = await CallAsync(req, ct);
            if (r.Ma != "401") return r;
            if (lan > 0) return new(EInvoiceOutcome.TuChoi, Ma: "UNAUTHORIZED", Loi: PosEInvoiceRules.ErrorText("UNAUTHORIZED", null));
        }
    }

    private async Task<(string? Token, EInvoiceReply? Loi)> TokenAsync(PosEInvoiceConfig c, bool moi, CancellationToken ct)
    {
        // Khóa theo cả bản mã hóa của secret: đổi mã kết nối là lấy mã truy cập mới.
        var key = $"{Base(c)}|{c.ClientId}|{c.SecretMaHoa}";
        if (!moi && _tokens.TryGetValue(key, out var t) && t.Het > DateTime.UtcNow) return (t.Token, null);
        if (_secrets.Unprotect(c.SecretMaHoa) is not { } secret)
            return (null, new(EInvoiceOutcome.TuChoi, Ma: "UNAUTHORIZED", Loi: "Không đọc được mã kết nối đã lưu. Vào Cài đặt nhập lại Client Secret."));
        using var req = new HttpRequestMessage(HttpMethod.Post, Base(c) + "/v1/token");
        req.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{c.ClientId}:{secret}")));
        var r = await CallAsync(req, ct);
        if (r.Ok && Str(r.Data, "access_token") is { } token)
        {
            var giay = r.Data.TryGetProperty("expires_in", out var e) && e.TryGetInt32(out var s) ? s : 3600;
            _tokens[key] = (token, DateTime.UtcNow.AddSeconds(Math.Max(60, giay - 300)));
            return (token, null);
        }
        _tokens.TryRemove(key, out _);
        // Chưa lấy được mã truy cập nghĩa là yêu cầu chính chưa hề được gửi.
        return (null, r.Ma == "401" ? new(EInvoiceOutcome.TuChoi, Ma: "UNAUTHORIZED", Loi: PosEInvoiceRules.ErrorText("UNAUTHORIZED", null))
            : r.KetQua == EInvoiceOutcome.TuChoi ? r : new(EInvoiceOutcome.ChuaGui, Loi: "Chưa kết nối được SePay. Kiểm tra mạng rồi thử lại."));
    }

    private async Task<EInvoiceReply> CallAsync(HttpRequestMessage req, CancellationToken ct)
    {
        try
        {
            using var res = await _http.CreateClient(ClientName).SendAsync(req, ct);
            var code = (int)res.StatusCode;
            JsonElement root = default;
            try
            {
                using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
                root = doc.RootElement.Clone();
            }
            catch (JsonException) { }
            var err = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("error", out var x) && x.ValueKind == JsonValueKind.Object ? x : default;
            var ma = Str(err, "code");
            var message = Str(err, "message") ?? Str(root, "message");
            if (code is >= 200 and < 300 && root.ValueKind == JsonValueKind.Object && !(root.TryGetProperty("success", out var ok) && ok.ValueKind == JsonValueKind.False))
                return root.TryGetProperty("data", out var data) ? new(EInvoiceOutcome.Ok, data) : new(EInvoiceOutcome.KhongRo, Loi: "SePay trả lời không đúng định dạng.");
            if (code == 401) return new(EInvoiceOutcome.TuChoi, Ma: "401");
            if (code == 404) return new(EInvoiceOutcome.KhongCo, Ma: ma, Loi: PosEInvoiceRules.ErrorText(ma, message));
            if (code == 429) return new(EInvoiceOutcome.ChuaGui, Loi: "SePay báo gọi quá nhanh, hệ thống sẽ tự thử lại.");
            if (code is >= 400 and < 500 || (ma != null && TuChoi500.Contains(ma))) return new(EInvoiceOutcome.TuChoi, Ma: ma, Loi: PosEInvoiceRules.ErrorText(ma, message));
            return new(EInvoiceOutcome.KhongRo, Ma: ma, Loi: $"Máy chủ SePay đang lỗi (HTTP {code}).");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            return new(EInvoiceOutcome.KhongRo, Loi: "Mất kết nối tới SePay.");
        }
    }

    public static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v)
            ? v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), _ => null } : null;

    private static IEnumerable<JsonElement> Items(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array ? a.EnumerateArray() : [];
}
