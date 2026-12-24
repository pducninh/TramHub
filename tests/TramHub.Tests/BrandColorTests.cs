using TramHub.Core.Shared;
using Xunit;

namespace TramHub.Tests;

/// <summary>Màu thương hiệu chủ đầu tư trên trang khách (BrandColor) — chỉ nhận mã màu, luôn đủ tương phản với chữ trắng.</summary>
public class BrandColorTests
{
    [Theory]
    [InlineData("#0B6E4F", "#0b6e4f")]
    [InlineData("0b6e4f", "#0b6e4f")]
    [InlineData(" #abc ", "#aabbcc")]
    public void Normalize_accepts_hex_forms(string input, string expected) =>
        Assert.Equal(expected, BrandColor.Normalize(input));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("red")]
    [InlineData("#12345")]
    [InlineData("#0b6e4f; } body { display:none")]
    [InlineData("url(javascript:alert(1))")]
    public void Normalize_rejects_anything_that_is_not_a_hex_colour(string? input) =>
        Assert.Null(BrandColor.Normalize(input));

    [Fact]
    public void Dark_colour_is_kept_as_is()
    {
        Assert.Equal("#0b6e4f", BrandColor.Readable("#0b6e4f"));
    }

    [Theory]
    [InlineData("#ffffff")]
    [InlineData("#f5c518")]
    [InlineData("#7fdbff")]
    [InlineData("#ff6b6b")]
    public void Light_colour_is_darkened_until_white_text_is_readable(string input)
    {
        var c = BrandColor.Readable(input)!;
        Assert.Matches("^#[0-9a-f]{6}$", c);
        Assert.True(BrandColor.ContrastWithWhite(c) >= BrandColor.MinContrast, $"{input} → {c}");
    }

    [Fact]
    public void Palette_derives_shades_and_rgb_from_readable_colour()
    {
        var p = BrandColor.Palette("#0b6e4f")!;
        Assert.Equal("#0b6e4f", p.Main);
        Assert.Equal("11, 110, 79", p.Rgb);
        Assert.True(BrandColor.ContrastWithWhite(p.Hover) > BrandColor.ContrastWithWhite(p.Main));
        Assert.True(BrandColor.ContrastWithWhite(p.Deep) > BrandColor.ContrastWithWhite(p.Hover));
        Assert.True(BrandColor.ContrastWithWhite(p.Soft) < 1.3); // nền nhạt gần trắng
        Assert.Null(BrandColor.Palette("không phải màu"));
    }
}
