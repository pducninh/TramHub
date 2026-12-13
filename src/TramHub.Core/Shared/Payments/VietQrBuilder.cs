using System.Globalization;
using System.Text;

namespace TramHub.Core.Shared.Payments;

/// <summary>Danh sách ngân hàng phổ biến tại Việt Nam theo mã BIN chuẩn NAPAS VietQR.</summary>
public sealed record VietBankInfo(string Bin, string ShortName, string FullName);

public static class VietBanks
{
    public static readonly IReadOnlyList<VietBankInfo> All =
    [
        new("970436", "Vietcombank", "Ngân hàng TMCP Ngoại thương Việt Nam"),
        new("970415", "VietinBank", "Ngân hàng TMCP Công thương Việt Nam"),
        new("970418", "BIDV", "Ngân hàng TMCP Đầu tư và Phát triển Việt Nam"),
        new("970405", "Agribank", "Ngân hàng Nông nghiệp và Phát triển Nông thôn"),
        new("970422", "MB Bank", "Ngân hàng TMCP Quân đội"),
        new("970407", "Techcombank", "Ngân hàng TMCP Kỹ thương Việt Nam"),
        new("970416", "ACB", "Ngân hàng TMCP Á Châu"),
        new("970432", "VPBank", "Ngân hàng TMCP Việt Nam Thịnh Vượng"),
        new("970423", "TPBank", "Ngân hàng TMCP Tiên Phong"),
        new("970403", "Sacombank", "Ngân hàng TMCP Sài Gòn Thương Tín"),
        new("970441", "VIB", "Ngân hàng TMCP Quốc tế Việt Nam"),
        new("970437", "HDBank", "Ngân hàng TMCP Phát triển TP.HCM"),
        new("970443", "SHB", "Ngân hàng TMCP Sài Gòn - Hà Nội"),
        new("970448", "OCB", "Ngân hàng TMCP Phương Đông"),
        new("970426", "MSB", "Ngân hàng TMCP Hàng Hải Việt Nam"),
        new("970428", "Nam A Bank", "Ngân hàng TMCP Nam Á"),
        new("970431", "Eximbank", "Ngân hàng TMCP Xuất Nhập khẩu Việt Nam"),
        new("970449", "LPBank", "Ngân hàng TMCP Lộc Phát Việt Nam"),
        new("970454", "BVBank", "Ngân hàng TMCP Bản Việt"),
        new("970406", "DongA Bank", "Ngân hàng TMCP Đông Á"),
    ];

    public static VietBankInfo? FindByBin(string? bin) =>
        string.IsNullOrWhiteSpace(bin) ? null : All.FirstOrDefault(b => b.Bin == bin.Trim());
}

/// <summary>
/// Tạo chuỗi mã QR chuyển khoản theo chuẩn NAPAS VietQR (EMVCo QR — QRIBFTTA).
/// Chạy thuần trong ứng dụng, không gọi API bên thứ ba, tương thích mọi ứng dụng ngân hàng tại Việt Nam.
/// </summary>
public static class VietQrBuilder
{
    public static string? BuildPayload(string? bankBin, string? accountNo, decimal amountVnd, string? description)
    {
        var bin = bankBin?.Trim();
        var acc = accountNo?.Trim().Replace(" ", "");
        if (string.IsNullOrEmpty(bin) || bin.Length != 6 || !bin.All(char.IsAsciiDigit)) return null;
        if (string.IsNullOrEmpty(acc) || acc.Length > 32) return null;

        var amount = (long)Math.Round(amountVnd, MidpointRounding.AwayFromZero);

        // Tag 38: Merchant Account Information (NAPAS 247 đến số tài khoản)
        var beneficiary = Tlv("00", bin) + Tlv("01", acc);
        var merchantAccount = Tlv("00", "A000000727") + Tlv("01", beneficiary) + Tlv("02", "QRIBFTTA");

        var sb = new StringBuilder(160);
        sb.Append(Tlv("00", "01"));                             // Payload Format Indicator
        sb.Append(Tlv("01", amount > 0 ? "12" : "11"));         // 12 = QR động (có số tiền), 11 = QR tĩnh
        sb.Append(Tlv("38", merchantAccount));                  // VietQR NAPAS
        sb.Append(Tlv("53", "704"));                            // VND
        if (amount > 0)
            sb.Append(Tlv("54", amount.ToString()));            // Số tiền nguyên (VNĐ)
        sb.Append(Tlv("58", "VN"));                             // Quốc gia

        var cleanDesc = CleanDescription(description);
        if (!string.IsNullOrEmpty(cleanDesc))
            sb.Append(Tlv("62", Tlv("08", cleanDesc)));         // Nội dung chuyển khoản

        sb.Append("6304");
        var crc = ComputeCrc16Ccitt(sb.ToString());
        sb.Append(crc);
        return sb.ToString();
    }

    public static string ComputeCrc16Ccitt(string input)
    {
        ushort crc = 0xFFFF;
        foreach (var b in Encoding.ASCII.GetBytes(input))
        {
            crc ^= (ushort)(b << 8);
            for (var i = 0; i < 8; i++)
                crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
        }
        return crc.ToString("X4");
    }

    private static string Tlv(string tag, string value) => $"{tag}{value.Length:D2}{value}";

    /// <summary>Chuẩn hóa nội dung chuyển khoản sang ASCII không dấu, tối đa 35 ký tự.</summary>
    private static string CleanDescription(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var norm = raw.Trim().Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(Math.Min(norm.Length, 35));
        foreach (var ch in norm)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            var up = char.ToUpperInvariant(ch);
            if (char.IsAsciiLetterOrDigit(up) || up is ' ' or '-')
                sb.Append(up);
            if (sb.Length >= 35) break;
        }
        return sb.ToString().Trim();
    }
}
