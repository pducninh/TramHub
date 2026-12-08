using EVStation.Core.Shared.Text;

namespace EVStation.Tests;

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
}
