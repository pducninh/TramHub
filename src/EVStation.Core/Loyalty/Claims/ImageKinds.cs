namespace EVStation.Core.Loyalty;

/// <summary>Nhận dạng ảnh theo nội dung (không tin đuôi tệp / content-type khách gửi).</summary>
public static class ImageKinds
{
    public const long MaxBytes = 8 * 1024 * 1024;

    public static (string Ext, string Mime)? Detect(byte[] b)
    {
        if (b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return (".jpg", "image/jpeg");
        if (b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return (".png", "image/png");
        if (b.Length > 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P')
            return (".webp", "image/webp");
        return null;
    }
}
