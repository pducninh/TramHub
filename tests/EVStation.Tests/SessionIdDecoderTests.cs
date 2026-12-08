using EVStation.Core.Sessions;

namespace EVStation.Tests;

public class SessionIdDecoderTests
{
    [Theory]
    // Ảnh chụp app: "Cắm sạc từ 15:05", ngày 01/12/2026
    [InlineData("6b0e7fadba6c7a76b17649e7", "2026-12-01 15:05:01")]
    // File Excel: Thời gian bắt đầu 27/11/2026 22:55:40
    [InlineData("6b09a7fb8c33719925584494", "2026-11-27 22:55:39")]
    [InlineData("6b09621d14694a9d8a4153c5", "2026-11-27 17:57:33")]
    [InlineData("6b0978213850c9381591683c", "2026-11-27 19:31:29")]
    public void Decodes_start_time_in_Vietnam_time(string id, string expected)
    {
        Assert.Equal(DateTime.Parse(expected), SessionIdDecoder.DecodeStartLocal(id));
    }

    [Theory]
    [InlineData(" 6B0E7FADBA6C7A76B17649E7 ", "6b0e7fadba6c7a76b17649e7")]
    [InlineData("6b0e 7fad ba6c 7a76 b176 49e7", "6b0e7fadba6c7a76b17649e7")]
    public void Normalizes_case_and_spaces(string raw, string expected)
    {
        Assert.Equal(expected, SessionIdDecoder.Normalize(raw));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("6b0e7fadba6c7a76b17649e")]   // 23 ký tự
    [InlineData("6b0e7fadba6c7a76b17649e7a")] // 25 ký tự
    [InlineData("6b0e7fadba6c7a76b17649eZ")]  // không phải hex
    public void Rejects_invalid_ids(string? raw)
    {
        Assert.Null(SessionIdDecoder.Normalize(raw));
        Assert.Null(SessionIdDecoder.DecodeStartLocal(raw));
        Assert.Null(SessionIdDecoder.StartTimeMatches(raw, DateTime.Now));
    }

    [Fact]
    public void Start_time_match_uses_two_minute_tolerance()
    {
        const string id = "6b09a7fb8c33719925584494"; // 22:55:39
        Assert.True(SessionIdDecoder.StartTimeMatches(id, new DateTime(2026, 11, 27, 22, 55, 40)));
        Assert.True(SessionIdDecoder.StartTimeMatches(id, new DateTime(2026, 11, 27, 22, 57, 30)));
        Assert.False(SessionIdDecoder.StartTimeMatches(id, new DateTime(2026, 11, 27, 23, 5, 0)));
        // Ảnh bị sửa ngày
        Assert.False(SessionIdDecoder.StartTimeMatches(id, new DateTime(2026, 11, 28, 22, 55, 40)));
    }
}
