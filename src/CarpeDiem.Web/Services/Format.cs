using System.Globalization;
using CarpeDiem.Core.Models;

namespace CarpeDiem.Web.Services;

public static class Format
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-CA");

    /// <summary>"Today", "Tomorrow", "Friday", "Dec 25" or "Jan 3, 2028".</summary>
    public static string Due(DateOnly date, DateOnly today)
    {
        var days = date.DayNumber - today.DayNumber;
        return days switch
        {
            0 => "Today",
            1 => "Tomorrow",
            -1 => "Yesterday",
            > 1 and < 7 => date.ToString("dddd", Culture),
            _ when date.Year == today.Year => date.ToString("MMM d", Culture),
            _ => date.ToString("MMM d, yyyy", Culture),
        };
    }

    public static string Time(TimeOnly time) =>
        (time.Minute == 0 ? time.ToString("h tt", CultureInfo.InvariantCulture) : time.ToString("h:mm tt", CultureInfo.InvariantCulture)).ToLowerInvariant();

    public static string LongDate(DateOnly date) => date.ToString("dddd, MMMM d", Culture);

    public static string Short(DateOnly date) => date.ToString("MMM d", Culture);

    public static string DueClass(DateOnly date, DateOnly today) =>
        date < today ? "overdue" : date == today ? "today" : date.DayNumber - today.DayNumber < 7 ? "soon" : string.Empty;

    /// <summary>"Read", "Read and Gym", "Read, Gym and Study".</summary>
    public static string JoinNames(IReadOnlyList<string> names) => names.Count switch
    {
        0 => string.Empty,
        1 => names[0],
        _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1],
    };

    public static string Percent(double ratio) => $"{Math.Round(ratio * 100):0}%";

    public static string PriorityClass(Priority priority) => $"p{(int)priority}";

    public static string Plural(int count, string singular, string? plural = null) =>
        $"{count} {(count == 1 ? singular : plural ?? singular + "s")}";
}
