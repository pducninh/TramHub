using System.Text.Json;

namespace TramHub.Core.Channels.Zalo;

/// <summary>Các trường cần dùng của một sự kiện webhook Zalo OA.</summary>
public sealed record ZaloEvent
{
    public string EventName { get; init; } = string.Empty;
    public string? AppId { get; init; }
    public string? OaId { get; init; }
    public string? UserId { get; init; }
    public string? MsgId { get; init; }
    public string? Timestamp { get; init; }
    public string? Text { get; init; }
    public string? ImageUrl { get; init; }
    public string? FileUrl { get; init; }
    public string? FileName { get; init; }
    public string? FileType { get; init; }
    public long? FileSize { get; init; }
    public string? InfoPhone { get; init; }
    public string? InfoName { get; init; }

    /// <summary>Sự kiện do OA tự gửi (oa_send_*) — chỉ ghi nhận, không xử lý.</summary>
    public bool FromOa => EventName.StartsWith("oa_", StringComparison.OrdinalIgnoreCase);

    public static ZaloEvent? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) return null;
            var name = Str(r, "event_name") ?? string.Empty;
            var fromOa = name.StartsWith("oa_", StringComparison.OrdinalIgnoreCase);

            string? image = null, fileUrl = null, fileName = null, fileType = null, text = null, msgId = null;
            long? fileSize = null;
            if (r.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.Object)
            {
                text = Str(m, "text");
                msgId = Str(m, "msg_id");
                ReadAttachments(m, name, ref image, ref fileUrl, ref fileName, ref fileType, ref fileSize);
            }
            // Một số phiên bản webhook Zalo đặt attachments ở cấp gốc thay vì trong message.
            if (image == null && fileUrl == null)
                ReadAttachments(r, name, ref image, ref fileUrl, ref fileName, ref fileType, ref fileSize);

            string? phone = null, infoName = null;
            if (r.TryGetProperty("info", out var info) && info.ValueKind == JsonValueKind.Object)
            {
                phone = Str(info, "phone");
                infoName = Str(info, "name");
            }

            return new ZaloEvent
            {
                EventName = name,
                AppId = Str(r, "app_id"),
                // Tin người dùng gửi: recipient = OA; tin OA gửi: sender = OA; follow/unfollow: oa_id.
                OaId = Str(r, "oa_id") ?? Id(r, fromOa ? "sender" : "recipient"),
                UserId = Id(r, fromOa ? "recipient" : "sender") ?? Id(r, "follower") ?? Str(r, "user_id"),
                MsgId = msgId,
                Timestamp = Str(r, "timestamp"),
                Text = text,
                ImageUrl = image,
                FileUrl = fileUrl,
                FileName = fileName,
                FileType = fileType,
                FileSize = fileSize,
                InfoPhone = phone,
                InfoName = infoName,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static void ReadAttachments(JsonElement parent, string eventName,
        ref string? image, ref string? fileUrl, ref string? fileName, ref string? fileType, ref long? fileSize)
    {
        if (!parent.TryGetProperty("attachments", out var atts) || atts.ValueKind != JsonValueKind.Array) return;
        foreach (var a in atts.EnumerateArray())
        {
            if (!a.TryGetProperty("payload", out var p) || p.ValueKind != JsonValueKind.Object) continue;
            var type = Str(a, "type");
            var url = Str(p, "url");
            if (string.IsNullOrEmpty(url)) continue;

            if (type == "file" || (type == null && eventName.Equals("user_send_file", StringComparison.OrdinalIgnoreCase)))
            {
                if (fileUrl == null)
                {
                    fileUrl = url;
                    fileName = Str(p, "name");
                    fileType = Str(p, "type");
                    if (long.TryParse(Str(p, "size"), out var sz)) fileSize = sz;
                }
            }
            else if (type is "image" or null && image == null)
            {
                image = url;
            }
        }
    }

    private static string? Id(JsonElement r, string name) =>
        r.TryGetProperty(name, out var o) && o.ValueKind == JsonValueKind.Object ? Str(o, "id") : null;

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v)
            ? v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), _ => null }
            : null;
}
