namespace CarpeDiem.Core.Scheduling;

/// <summary>An inclusive range of calendar days.</summary>
public readonly record struct DateRange(DateOnly Start, DateOnly End)
{
    public bool Contains(DateOnly date) => date >= Start && date <= End;

    public int Days => End.DayNumber - Start.DayNumber + 1;

    public static DateRange Single(DateOnly day) => new(day, day);
}

public static class DateOnlyExtensions
{
    /// <summary>The Monday on or before <paramref name="date"/>.</summary>
    public static DateOnly StartOfWeek(this DateOnly date) => date.AddDays(-date.DayOfWeek.IsoOffset());

    public static DateOnly StartOfMonth(this DateOnly date) => new(date.Year, date.Month, 1);

    public static int MonthsSince(this DateOnly date, DateOnly origin) =>
        (date.Year - origin.Year) * 12 + (date.Month - origin.Month);

    /// <summary>Adds months while pinning the day to <paramref name="preferredDay"/> (clamped to the month's length).</summary>
    public static DateOnly AddMonthsPinned(this DateOnly date, int months, int preferredDay)
    {
        var first = date.StartOfMonth().AddMonths(months);
        var day = Math.Min(preferredDay, DateTime.DaysInMonth(first.Year, first.Month));
        return new DateOnly(first.Year, first.Month, day);
    }
}
