using TramHub.Core.Shared.Text;

namespace TramHub.Tests;

public class TextNormalizerTests
{
    [Theory]
    [InlineData("0912 345 678", "0912345678")]
    [InlineData("+84 912 345 678", "0912345678")]
    [InlineData("84912345678", "0912345678")]
    [InlineData("0912.345.678", "0912345678")]
    public void Normalizes_vietnam_phone(string raw, string expected) =>
        Assert.Equal(expected, TextNormalizer.Phone(raw));

    [Theory]
    [InlineData(null)]
    [InlineData("12345")]
    [InlineData("1912345678")]
    public void Rejects_bad_phone(string? raw) => Assert.Null(TextNormalizer.Phone(raw));

    [Fact]
    public void Header_key_strips_accents_and_symbols() =>
        Assert.Equal("tongdientieuthukwh", TextNormalizer.Key("Tổng Điện Tiêu Thụ (kWh)"));

    [Theory]
    [InlineData("Trạm Sạc Hồng Thanh", "tram-sac-hong-thanh")]
    [InlineData("Hồng Thanh", "hong-thanh")]
    [InlineData("  hong-thanh  ", "hong-thanh")]
    [InlineData("Trạm Đắk Lắk #1", "tram-dak-lak-1")]
    [InlineData("   ", "")]
    public void Slug_creates_clean_url_segment(string raw, string expected) =>
        Assert.Equal(expected, TextNormalizer.Slug(raw));

    [Theory]
    [InlineData("382910482910", "https://zalo.me/382910482910")]
    [InlineData("zalo.me/hongthanh", "https://zalo.me/hongthanh")]
    [InlineData("https://oa.zalo.me/382910482910/", "https://oa.zalo.me/382910482910")]
    public void ZaloOaUrl_normalizes_valid_inputs(string raw, string expected) =>
        Assert.Equal(expected, TextNormalizer.ZaloOaUrl(raw));

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("123")]
    [InlineData("https://evil.example.com/phish")]
    [InlineData("javascript:alert(1)")]
    public void ZaloOaUrl_rejects_invalid_or_external_links(string? raw) =>
        Assert.Null(TextNormalizer.ZaloOaUrl(raw));
}
