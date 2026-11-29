using OpsBound.Contracts.Time;

namespace OpsBound.Tests;

public class BritishTimeTests
{
    [Fact]
    public void Winter_clock_matches_utc()
    {
        var time = new FixedTime(new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero));

        var now = BritishTime.Now(time);

        Assert.Equal(new DateOnly(2026, 1, 15), BritishTime.Today(time));
        Assert.Equal(TimeSpan.Zero, now.Offset);
        Assert.Equal("15/01/2026 12:00", now.ToString("g", BritishTime.Culture));
    }

    [Fact]
    public void Summer_day_starts_an_hour_before_utc()
    {
        var time = new FixedTime(new DateTimeOffset(2026, 6, 21, 23, 30, 0, TimeSpan.Zero));

        var now = BritishTime.Now(time);

        Assert.Equal(new DateOnly(2026, 6, 22), BritishTime.Today(time));
        Assert.Equal(TimeSpan.FromHours(1), now.Offset);
        Assert.Equal("22/06/2026 00:30", now.ToString("g", BritishTime.Culture));
    }

    private sealed class FixedTime(DateTimeOffset utc) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utc;
    }
}
