using System.Text;

namespace TramHub.Core.Shared.Security;

/// <summary>
/// Xác thực 2 lớp (mã 6 số đổi mỗi 30 giây từ ứng dụng Google Authenticator / Microsoft Authenticator…) cho tài khoản quản trị.
/// Phần thuần: chuẩn hóa mã, khóa hiển thị, đường dẫn otpauth cho QR, ai bắt buộc bật.
/// </summary>
public static class TwoFactorRules
{
    /// <summary>Số mã dự phòng cấp mỗi lần (dùng khi mất điện thoại — mỗi mã dùng 1 lần).</summary>
    public const int RecoveryCodeCount = 10;

    /// <summary>Mã 6 số người dùng gõ: bỏ khoảng trắng / gạch; null nếu không đúng 6 chữ số.</summary>
    public static string? NormalizeCode(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = new string(raw.Where(ch => !char.IsWhiteSpace(ch) && ch != '-').ToArray());
        return s.Length == 6 && s.All(char.IsAsciiDigit) ? s : null;
    }

    /// <summary>Mã dự phòng (dạng XXXXX-XXXXX): chữ hoa, bỏ khoảng trắng, tự thêm gạch giữa nếu người dùng gõ liền 10 ký tự.</summary>
    public static string? NormalizeRecoveryCode(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = new string(raw.Where(ch => !char.IsWhiteSpace(ch)).ToArray()).ToUpperInvariant();
        if (s.Length == 10 && !s.Contains('-')) s = s[..5] + "-" + s[5..];
        return s.Length == 11 && s[5] == '-' && s.Remove(5, 1).All(char.IsAsciiLetterOrDigit) ? s : null;
    }

    /// <summary>Khóa bí mật hiển thị để gõ tay vào ứng dụng: chữ thường, nhóm 4 ký tự.</summary>
    public static string FormatKey(string key)
    {
        var k = key.Replace(" ", "").ToLowerInvariant();
        var sb = new StringBuilder();
        for (var i = 0; i < k.Length; i++)
        {
            if (i > 0 && i % 4 == 0) sb.Append(' ');
            sb.Append(k[i]);
        }
        return sb.ToString();
    }

    /// <summary>Nội dung QR cho ứng dụng xác thực (chuẩn Key URI của Google Authenticator).</summary>
    public static string AuthenticatorUri(string issuer, string account, string key)
    {
        var i = Uri.EscapeDataString(issuer);
        return $"otpauth://totp/{i}:{Uri.EscapeDataString(account)}?secret={key.Replace(" ", "")}&issuer={i}&digits=6";
    }

    /// <summary>Tài khoản này có bắt buộc bật xác thực 2 lớp không (theo cấu hình mục "BaoMat").</summary>
    public static bool Required(bool laSuperAdmin, bool laChuDauTu, bool batBuocSuperAdmin, bool batBuocChuDauTu) =>
        (laSuperAdmin && batBuocSuperAdmin) || (laChuDauTu && batBuocChuDauTu);
}
