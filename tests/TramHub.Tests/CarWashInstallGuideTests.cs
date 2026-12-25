using System.Text.RegularExpressions;
using TramHub.Core.CarWash;

namespace TramHub.Tests;

/// <summary>Hướng dẫn lắp tủ trong trang quản lý: sửa tệp gốc ở docs/iot/esp32-carwash lúc phát.</summary>
public class CarWashInstallGuideTests
{
    private const string Pem =
        "-----BEGIN PUBLIC KEY-----\n" +
        "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEabcdefghijklmnopqrstuvwxyzABCD\n" +
        "EFGHIJKLMNOPQRSTUVWXYZ0123456789+/abcdefghijklmnopqrstuvwxyzAB==\n" +
        "-----END PUBLIC KEY-----\n";

    private static string Doc(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "TramHub.slnx"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!.FullName, "docs", "iot", "esp32-carwash", name));
    }

    [Fact]
    public void Downloaded_ino_blanks_device_secrets_sets_server_and_embeds_public_key()
    {
        var ino = CarWashInstallGuide.RenderIno(Doc(CarWashInstallGuide.TepChuongTrinh), "https://may-chu.vn/", Pem);

        Assert.Contains("const char* WIFI_SSID       = \"\";", ino);
        Assert.Contains("const char* WIFI_PASSWORD   = \"\";", ino);
        Assert.Contains("const char* DEVICE_ID       = \"\";", ino);
        Assert.Contains("const char* DEVICE_KEY      = \"\";", ino);
        Assert.Contains("const char* SERVER_BASE_URL = \"https://may-chu.vn\";", ino);
        Assert.DoesNotContain("FIRMWARE_PUBLIC_KEY_PEM = nullptr;", ino);
        Assert.Contains("  \"-----BEGIN PUBLIC KEY-----\\n\"", ino);
        Assert.Contains("  \"-----END PUBLIC KEY-----\\n\";", ino);
        Assert.NotNull(CarWashInstallGuide.VersionOf(ino));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("khong-phai-pem")]
    [InlineData("-----BEGIN PUBLIC KEY-----\nabc\"); system(\"x\n-----END PUBLIC KEY-----")]
    public void Missing_or_unsafe_public_key_leaves_ota_disabled(string? pem)
    {
        Assert.Null(CarWashInstallGuide.PemLines(pem));
        var ino = CarWashInstallGuide.RenderIno(Doc(CarWashInstallGuide.TepChuongTrinh), "https://may-chu.vn", pem);
        Assert.Contains("const char* FIRMWARE_PUBLIC_KEY_PEM = nullptr;", ino);
    }

    [Fact]
    public void Pem_from_appsettings_with_escaped_newlines_is_accepted()
        => Assert.Equal(4, CarWashInstallGuide.PemLines(Pem.Replace("\n", "\\n"))!.Count);

    [Fact]
    public void Repository_ino_never_holds_a_real_device_key_or_wifi()
    {
        var ino = Doc(CarWashInstallGuide.TepChuongTrinh);
        var key = Regex.Match(ino, "^const char\\* DEVICE_KEY\\s*=\\s*\"([^\"]*)\"", RegexOptions.Multiline).Groups[1].Value;
        Assert.DoesNotMatch("^[0-9a-f]{32,}$", key);
        Assert.Contains("const char* WIFI_PASSWORD   = \"MAT_KHAU_WIFI\";", ino);
    }

    [Fact]
    public void Guide_pages_link_to_each_other_inside_the_system_and_use_local_font()
    {
        foreach (var (tep, _) in CarWashInstallGuide.Trang)
        {
            var html = CarWashInstallGuide.RenderPage(Doc(tep), t => "/Manage/LapTuRuaXe/Trang?tep=" + t,
                "/Manage/LapTuRuaXe", "https://may-chu.vn", "/css/tokens.css");

            Assert.DoesNotContain("fonts.googleapis.com", html);
            Assert.Contains("<link rel=\"stylesheet\" href=\"/css/tokens.css\">", html);
            Assert.DoesNotContain("href=\"README.md\"", html);
            Assert.DoesNotContain("https://tramhub.vn", html);
            Assert.Contains("← Hướng dẫn lắp tủ", html);
            foreach (var (other, _) in CarWashInstallGuide.Trang)
                Assert.DoesNotContain($"href=\"{other}\"", html);
        }
    }

    [Theory]
    [InlineData("../appsettings.json")]
    [InlineData("README.md")]
    [InlineData("esp32-carwash.ino")]
    [InlineData(null)]
    public void Only_listed_guide_pages_can_be_opened(string? tep) => Assert.False(CarWashInstallGuide.LaTrang(tep));
}
