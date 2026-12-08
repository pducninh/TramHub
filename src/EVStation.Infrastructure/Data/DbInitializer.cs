using EVStation.Core.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace EVStation.Infrastructure.Data;

public static class DbInitializer
{
    /// <summary>
    /// Áp dụng migration (CSDL riêng của EVStation), tạo vai trò và tài khoản Super Admin đầu tiên
    /// từ cấu hình "Seed:SuperAdmin" nếu nền tảng chưa có Super Admin nào.
    /// </summary>
    public static async Task InitializeAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("DbInitializer");
        var db = sp.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();

        var roleManager = sp.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in Roles.All)
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));

        var userManager = sp.GetRequiredService<UserManager<ApplicationUser>>();
        if ((await userManager.GetUsersInRoleAsync(Roles.SuperAdmin)).Count > 0) return;

        var cfg = sp.GetRequiredService<IConfiguration>().GetSection("Seed:SuperAdmin");
        var phone = cfg["SoDienThoai"];
        var password = cfg["MatKhau"];
        if (string.IsNullOrWhiteSpace(phone) || string.IsNullOrWhiteSpace(password))
        {
            log.LogWarning("Chưa có Super Admin. Khai báo Seed:SuperAdmin:SoDienThoai và MatKhau trong appsettings rồi chạy lại.");
            return;
        }

        var user = new ApplicationUser
        {
            UserName = phone,
            PhoneNumber = phone,
            Email = cfg["Email"],
            HoTen = cfg["HoTen"] ?? "Quản trị nền tảng",
        };
        var result = await userManager.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            log.LogError("Không tạo được Super Admin: {Errors}", string.Join("; ", result.Errors.Select(e => e.Description)));
            return;
        }
        await userManager.AddToRoleAsync(user, Roles.SuperAdmin);
        log.LogInformation("Đã tạo tài khoản Super Admin {Phone}.", phone);
    }
}
