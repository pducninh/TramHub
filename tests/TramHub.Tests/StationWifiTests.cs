using TramHub.Core.Shared;
using Xunit;

namespace TramHub.Tests;

/// <summary>Wi-Fi trên bảng để bàn (StationWifi) — mã QR chuẩn "WIFI:" camera điện thoại đọc được.</summary>
public class StationWifiTests
{
    [Fact]
    public void Qr_has_wpa_name_and_password()
        => Assert.Equal("WIFI:T:WPA;S:Tram Sac Hong Thanh;P:123456789;;", StationWifi.QrPayload("Tram Sac Hong Thanh", "123456789"));

    [Fact]
    public void Qr_without_password_is_open_network()
        => Assert.Equal("WIFI:T:nopass;S:Cafe;;", StationWifi.QrPayload("Cafe", null));

    [Fact]
    public void Qr_escapes_special_characters()
        => Assert.Equal(@"WIFI:T:WPA;S:A\;B\:C;P:p\,a\""s\\s12;;", StationWifi.QrPayload("A;B:C", "p,a\"s\\s12"));

    [Fact]
    public void No_name_no_qr() => Assert.Null(StationWifi.QrPayload("  ", "123456789"));

    [Theory]
    [InlineData("Tram Sac Hong Thanh", "123456789", true)]
    [InlineData("Cafe", null, true)]
    [InlineData(null, null, true)]
    [InlineData(null, "123456789", false)]
    [InlineData("Cafe", "1234567", false)]
    [InlineData("123456789012345678901234567890123", "123456789", false)]
    public void Validate(string? ten, string? matKhau, bool ok)
        => Assert.Equal(ok, StationWifi.Validate(ten, matKhau) == null);
}
