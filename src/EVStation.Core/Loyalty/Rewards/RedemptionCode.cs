using System.Security.Cryptography;

namespace EVStation.Core.Loyalty;

/// <summary>Quy đổi điểm của module tích điểm sạc.</summary>
public static class PointRules
{
    /// <summary>1 kWh = 1 điểm, làm tròn xuống. Khách được miễn phí sạc vẫn tích điểm.</summary>
    public static int FromKwh(decimal kwh) => kwh <= 0 ? 0 : (int)Math.Floor(kwh);
}

/// <summary>Mã khuyến mãi 8 ký tự, bỏ các ký tự dễ nhầm (0/O, 1/I/L).</summary>
public static class RedemptionCode
{
    public const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    public const int Length = 8;

    public static string New()
    {
        Span<char> c = stackalloc char[Length];
        for (var i = 0; i < Length; i++) c[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        return new string(c);
    }

    /// <summary>"ABCD2345" → "EV-ABCD-2345".</summary>
    public static string Display(string code) => code.Length == Length ? $"EV-{code[..4]}-{code[4..]}" : code;

    /// <summary>Chấp nhận "ev-abcd-2345", "ABCD 2345", "EVABCD2345"… Trả null nếu không hợp lệ.</summary>
    public static string? Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = new string(raw.ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
        if (s.StartsWith("EV") && s.Length == Length + 2) s = s[2..];
        if (s.Length != Length || s.Any(ch => !Alphabet.Contains(ch))) return null;
        return s;
    }
}
