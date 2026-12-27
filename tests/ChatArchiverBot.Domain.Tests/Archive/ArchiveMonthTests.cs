using ChatArchiverBot.Domain.Archive;

namespace ChatArchiverBot.Domain.Tests.Archive;

public class ArchiveMonthTests
{
    [Fact]
    public void Of_MinuteBeforeAndAfterKyivMidnight_AreDifferentMonths()
    {
        Assert.Equal(new ArchiveMonth(2026, 11), ArchiveMonth.Of(Kyiv.Local(2026, 11, 30, 23, 59), Kyiv.Zone));
        Assert.Equal(new ArchiveMonth(2026, 12), ArchiveMonth.Of(Kyiv.Local(2026, 12, 1, 0, 1), Kyiv.Zone));
    }

    [Fact]
    public void Of_UtcEveningOfLastDay_IsAlreadyNextMonthInKyiv()
    {
        var utc = new DateTimeOffset(2026, 12, 31, 22, 30, 0, TimeSpan.Zero);

        Assert.Equal(new ArchiveMonth(2027, 1), ArchiveMonth.Of(utc, Kyiv.Zone));
    }

    [Fact]
    public void ToString_AndParse_RoundTrip()
    {
        Assert.Equal("2026-03", new ArchiveMonth(2026, 3).ToString());
        Assert.Equal(new ArchiveMonth(2026, 3), ArchiveMonth.Parse("2026-03"));
        Assert.Null(ArchiveMonth.Parse("2026-13"));
        Assert.Null(ArchiveMonth.Parse("notes"));
    }

    [Fact]
    public void Constructor_MonthOutOfRange_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ArchiveMonth(2026, 13));
    }
}
