using CozyCouch.Core.Library;

namespace CozyCouch.Core.Tests.Library;

public class RelativeTimeTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, "just now")]
    [InlineData(59, "just now")]
    [InlineData(60, "1 min ago")]
    [InlineData(5 * 60, "5 min ago")]
    [InlineData(59 * 60 + 59, "59 min ago")]
    [InlineData(60 * 60, "1 h ago")]
    [InlineData(23 * 3600 + 3599, "23 h ago")]
    [InlineData(24 * 3600, "1 d ago")]
    [InlineData(59 * 86400, "59 d ago")]
    [InlineData(60 * 86400, "60 d ago")]
    public void Format_PicksTheLargestUnit(int secondsAgo, string expected) =>
        Assert.Equal(expected, RelativeTime.Format(Now.AddSeconds(-secondsAgo), Now));

    [Fact]
    public void Format_BeyondSixtyDays_IsTheDate()
    {
        var at = new DateTimeOffset(2026, 9, 1, 12, 0, 0, TimeSpan.Zero);

        Assert.Equal("2026-09-01", RelativeTime.Format(at, Now));
    }

    [Fact]
    public void Format_ForATimeInTheFuture_IsJustNow() =>
        Assert.Equal("just now", RelativeTime.Format(Now.AddMinutes(10), Now));
}
