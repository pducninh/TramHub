using System.Security.Cryptography;

namespace TramHub.Core.CarWash;

/// <summary>Bản chương trình ESP32 đang ở bước nào. Chỉ Thử nghiệm / Phát hành mới được mời tủ tải về.</summary>
public enum CarWashFirmwareStatus
{
    /// <summary>Mới tải lên, chưa tủ nào nhận.</summary>
    Nhap = 0,
    /// <summary>Chỉ các tủ có mã trong <see cref="CarWashFirmware.MaThietBiThuNghiem"/> nhận.</summary>
    ThuNghiem = 1,
    /// <summary>Mọi tủ có chương trình cũ hơn đều nhận.</summary>
    PhatHanh = 2,
    /// <summary>Đã ngừng (lỗi, thay bằng bản khác) — không mời tủ nào nữa.</summary>
    Ngung = 3,
}

/// <summary>
/// Bản chương trình ESP32 tủ rửa xe để cập nhật từ xa (bảng cấp nền tảng, KHÔNG thuộc chủ đầu tư, chỉ Super Admin).
/// Tệp .bin lưu ở App_Data/firmware/{TenTep}; chữ ký do người giữ khóa riêng ký NGOÀI máy chủ (tools/ky-chuong-trinh.ps1),
/// máy chủ và ESP32 cùng kiểm bằng khóa công khai — lộ máy chủ cũng không nạp được chương trình lạ vào tủ.
/// </summary>
public class CarWashFirmware
{
    public int Id { get; set; }
    /// <summary>Phiên bản dạng 1.5.0, duy nhất; phải khớp FIRMWARE_VERSION trong tệp .ino.</summary>
    public string PhienBan { get; set; } = string.Empty;
    /// <summary>Tên tệp ngẫu nhiên 32 hex + ".bin".</summary>
    public string TenTep { get; set; } = string.Empty;
    public int KichThuoc { get; set; }
    /// <summary>SHA-256 của tệp (hex thường).</summary>
    public string Sha256 { get; set; } = string.Empty;
    /// <summary>Chữ ký ECDSA P-256 trên SHA-256 của tệp (DER, base64).</summary>
    public string ChuKy { get; set; } = string.Empty;
    public string? GhiChu { get; set; }
    public CarWashFirmwareStatus TrangThai { get; set; }
    /// <summary>Mã thiết bị nhận bản thử nghiệm, cách nhau dấu phẩy.</summary>
    public string? MaThietBiThuNghiem { get; set; }
    public DateTime TaiLenLuc { get; set; } = DateTime.Now;
    public string? NguoiTaiLen { get; set; }
}

/// <summary>Bản cập nhật mời một tủ tải về (đi kèm câu trả lời "không có lệnh").</summary>
public sealed record CarWashFirmwareOffer(int Id, string PhienBan, int KichThuoc, string Sha256, string ChuKy);

/// <summary>Quy tắc thuần cho cập nhật chương trình ESP32 từ xa.</summary>
public static class CarWashFirmwareRules
{
    /// <summary>Chương trình đầu tiên biết tự cập nhật — tủ cũ hơn phải nạp bằng dây một lần.</summary>
    public static readonly Version FirmwareCapNhatTuXa = new(1, 5, 0);

    /// <summary>Vùng chương trình của bảng phân vùng "Minimal SPIFFS (1.9MB APP with OTA)".</summary>
    public const int KichThuocToiDa = 0x1E0000;
    public const int KichThuocToiThieu = 64 * 1024;

    /// <summary>Byte đầu của ảnh chương trình ESP32 (ESP_IMAGE_HEADER_MAGIC).</summary>
    public const byte MagicByte = 0xE9;

    public static Version? ParseVersion(string? v)
    {
        if (string.IsNullOrWhiteSpace(v)) return null;
        return Version.TryParse(v.Trim(), out var r) && r.Major >= 0 && r.Minor >= 0 && r.Build >= 0 && r.Revision < 0 ? r : null;
    }

    public static bool CoTheCapNhatTuXa(string? firmware) =>
        ParseVersion(firmware) is { } v && v >= FirmwareCapNhatTuXa;

    /// <summary>Mã thiết bị có trong danh sách thử nghiệm (không phân biệt hoa thường, bỏ khoảng trắng).</summary>
    public static bool TrongDanhSach(string? danhSach, string maThietBi) =>
        !string.IsNullOrWhiteSpace(danhSach)
        && danhSach.Split([',', ';', '\n', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(m => string.Equals(m, maThietBi, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Bản mời tủ cập nhật: bản MỚI NHẤT tủ được nhận (phát hành, hoặc thử nghiệm có mã tủ) và mới hơn chương trình tủ
    /// đang chạy. Tủ chưa biết tự cập nhật (&lt; 1.5.0) thì không mời. Không bao giờ mời bản cũ hơn (không hạ cấp).
    /// </summary>
    public static CarWashFirmware? Offer(IEnumerable<CarWashFirmware> firmwares, string maThietBi, string? firmwareDangChay)
    {
        if (ParseVersion(firmwareDangChay) is not { } current || current < FirmwareCapNhatTuXa) return null;
        return firmwares
            .Where(f => f.TrangThai == CarWashFirmwareStatus.PhatHanh
                        || (f.TrangThai == CarWashFirmwareStatus.ThuNghiem && TrongDanhSach(f.MaThietBiThuNghiem, maThietBi)))
            .Select(f => (F: f, V: ParseVersion(f.PhienBan)))
            .Where(x => x.V != null && x.V > current)
            .OrderByDescending(x => x.V)
            .Select(x => x.F)
            .FirstOrDefault();
    }

    /// <summary>Tủ được phép tải bản này (cùng điều kiện mời, trừ so phiên bản).</summary>
    public static bool DuocTai(CarWashFirmware f, string maThietBi) =>
        f.TrangThai == CarWashFirmwareStatus.PhatHanh
        || (f.TrangThai == CarWashFirmwareStatus.ThuNghiem && TrongDanhSach(f.MaThietBiThuNghiem, maThietBi));

    /// <summary>Kiểm tệp tải lên; null = hợp lệ.</summary>
    public static string? ValidateFile(byte[] bin)
    {
        if (bin.Length < KichThuocToiThieu) return "Tệp quá nhỏ, không phải chương trình ESP32.";
        if (bin.Length > KichThuocToiDa)
            return "Tệp lớn hơn 1,9 MB: không vừa vùng chương trình. Biên dịch với bảng phân vùng \"Minimal SPIFFS (1.9MB APP with OTA)\".";
        if (bin[0] != MagicByte) return "Đây không phải tệp chương trình ESP32 (.bin xuất từ Arduino IDE).";
        return null;
    }

    public static string Sha256Hex(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    /// <summary>Kiểm chữ ký ECDSA P-256 (DER, như openssl dgst -sha256 -sign tạo ra) bằng khóa công khai PEM.</summary>
    public static bool VerifySignature(byte[] bin, byte[] signature, string? publicKeyPem)
    {
        if (string.IsNullOrWhiteSpace(publicKeyPem) || signature.Length == 0) return false;
        try
        {
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportFromPem(publicKeyPem);
            if (ecdsa.KeySize != 256) return false;
            return ecdsa.VerifyData(bin, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        }
        catch (Exception e) when (e is CryptographicException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Mã lỗi ESP32 gửi (header chỉ chữ không dấu) → câu cho Super Admin.</summary>
    private static readonly Dictionary<string, string> OtaErrors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["nokey"] = "tủ chưa có khóa công khai, phải nạp dây bản có FIRMWARE_PUBLIC_KEY_PEM",
        ["connect"] = "không mở được kết nối tải",
        ["notfound"] = "máy chủ không cho tải bản này",
        ["http"] = "máy chủ trả lỗi khi tải",
        ["size"] = "kích thước tệp không khớp",
        ["space"] = "không đủ chỗ: tủ chưa dùng bảng phân vùng có OTA, phải nạp dây lại",
        ["write"] = "lỗi ghi bộ nhớ",
        ["timeout"] = "mạng đứng giữa chừng khi tải",
        ["sha"] = "tệp tải về bị hỏng (sai SHA-256)",
        ["sig"] = "sai chữ ký: tủ không tin bản này",
        ["image"] = "tệp không phải chương trình ESP32 hợp lệ",
    };

    /// <summary>Lỗi ESP32 báo lại (header X-Ota-Error dạng "1.5.1:sig") → "1.5.1: sai chữ ký…", cắt gọn để lưu.</summary>
    public static string? CleanError(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = new string(raw.Trim().Where(c => !char.IsControl(c)).ToArray());
        var i = s.IndexOf(':');
        if (i > 0 && OtaErrors.TryGetValue(s[(i + 1)..].Trim(), out var text)) s = $"{s[..i]}: {text}";
        return s.Length <= 200 ? s : s[..200];
    }
}
