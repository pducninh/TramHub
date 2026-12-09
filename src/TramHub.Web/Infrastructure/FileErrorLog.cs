using System.Text;

namespace TramHub.Web.Infrastructure;

/// <summary>
/// Ghi lỗi khởi động và lỗi 500 ra tệp trong App_Data/logs/ để dễ chẩn đoán trên hosting IIS (lỗi 500.30, 500)
/// mà không lộ chi tiết kỹ thuật ra trình duyệt người dùng.
/// </summary>
public static class FileErrorLog
{
    private static readonly object Gate = new();

    public static void Write(string rootDir, string fileName, string context, Exception ex)
    {
        try
        {
            var dir = Path.Combine(rootDir, "logs");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, fileName);
            var sb = new StringBuilder();
            sb.AppendLine($"================ {DateTime.Now:yyyy-MM-dd HH:mm:ss} | {context} ================");
            sb.AppendLine(ex.ToString());
            sb.AppendLine();
            lock (Gate)
            {
                File.AppendAllText(path, sb.ToString(), Encoding.UTF8);
            }
        }
        catch
        {
            // Nếu App_Data chưa có quyền ghi thì in ra stderr để IIS stdout log bắt được.
            try { Console.Error.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {context}: {ex}"); } catch { }
        }
    }
}
