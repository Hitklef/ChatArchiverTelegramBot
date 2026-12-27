using System.Globalization;

namespace ChatArchiverBot.Domain.Archive;

/// <summary>A calendar month of the archive, counted in the time zone of the archive.</summary>
public readonly record struct ArchiveMonth
{
    private const int MonthsInYear = 12;

    public ArchiveMonth(int year, int month)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(year, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(month, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(month, MonthsInYear);
        Year = year;
        Month = month;
    }

    public int Year { get; }

    public int Month { get; }

    public static ArchiveMonth Of(DateTimeOffset instant, TimeZoneInfo zone)
    {
        DateTimeOffset local = TimeZoneInfo.ConvertTime(instant, zone);
        return new ArchiveMonth(local.Year, local.Month);
    }

    /// <summary>Reads the form produced by <see cref="ToString"/>; null when the text is not a month.</summary>
    public static ArchiveMonth? Parse(string? text)
    {
        bool parsed = DateTime.TryParseExact(
            text, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime value);
        return parsed ? new ArchiveMonth(value.Year, value.Month) : null;
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Year:D4}-{Month:D2}");
}
