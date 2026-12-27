using Microsoft.EntityFrameworkCore;

namespace TramHub.Infrastructure.Shared;

/// <summary>
/// Nhận diện lỗi CSDL khi hai yêu cầu chạy cùng lúc (khóa chéo, trùng chỉ mục). EF bọc lỗi khóa chéo trong
/// <see cref="InvalidOperationException"/> nên phải xét cả chuỗi lỗi gốc, không chỉ lỗi ngoài cùng.
/// </summary>
public static class DbConflicts
{
    public static bool IsConflict(Exception? ex)
    {
        for (; ex != null; ex = ex.InnerException)
            if (ex is DbUpdateException || ex.GetType().Name == "SqlException") return true;
        return false;
    }
}
