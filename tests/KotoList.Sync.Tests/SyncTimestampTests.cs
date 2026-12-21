namespace KotoList.Sync.Tests;

public class SyncTimestampTests
{
    [Theory]
    [InlineData("2026-12-21T03:10:00.123Z", 123)]
    [InlineData("2026-12-21T03:10:00Z", 0)]
    [InlineData("2026-12-21T03:10:00.1Z", 100)]
    [InlineData("2026-12-21T03:10:00.1239999Z", 123)]
    [InlineData("2026-12-21T12:10:00.123+09:00", 123)]
    [InlineData(" 2026-12-21T03:10:00.123Z ", 123)]
    public void TryParse_書き方が違っても読み_ミリ秒より細かい値は切り捨てる(string text, int millis)
    {
        SyncTimestamp.TryParse(text, out var value).ShouldBeTrue();
        value.ShouldBe(new DateTimeOffset(2026, 12, 21, 3, 10, 0, millis, TimeSpan.Zero));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2026-12-21")]
    [InlineData("2026-13-01T00:00:00Z")]
    [InlineData("2026-12-21T03:10:00")]
    [InlineData("2026-12-21 03:10:00Z")]
    public void TryParse_日時として読めない値(string? text)
    {
        SyncTimestamp.TryParse(text, out _).ShouldBeFalse();
    }

    [Fact]
    public void Format_UTCでミリ秒まで書く()
    {
        var value = new DateTimeOffset(2026, 12, 21, 12, 10, 0, 123, TimeSpan.FromHours(9)).AddTicks(9999);

        SyncTimestamp.Format(value).ShouldBe("2026-12-21T03:10:00.123Z");
    }

    [Fact]
    public void Date_年月日で読み書きする()
    {
        SyncTimestamp.FormatDate(new DateOnly(2026, 1, 2)).ShouldBe("2026-01-02");
        SyncTimestamp.TryParseDate("2026-01-02", out var date).ShouldBeTrue();
        date.ShouldBe(new DateOnly(2026, 1, 2));
        SyncTimestamp.TryParseDate("2026/01/02", out _).ShouldBeFalse();
    }
}
