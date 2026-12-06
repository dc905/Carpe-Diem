namespace CarpeDiem.Core.Scheduling;

/// <summary>A set of days of the week, stored as bit flags (Monday = bit 0 … Sunday = bit 6).</summary>
[Flags]
public enum Weekdays
{
    None = 0,
    Monday = 1 << 0,
    Tuesday = 1 << 1,
    Wednesday = 1 << 2,
    Thursday = 1 << 3,
    Friday = 1 << 4,
    Saturday = 1 << 5,
    Sunday = 1 << 6,

    WorkWeek = Monday | Tuesday | Wednesday | Thursday | Friday,
    Weekend = Saturday | Sunday,
    All = WorkWeek | Weekend,
}

public static class WeekdaysExtensions
{
    private static readonly string[] ShortNames = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];

    /// <summary>Offset of a day inside an ISO week (Monday = 0 … Sunday = 6).</summary>
    public static int IsoOffset(this DayOfWeek day) => ((int)day + 6) % 7;

    public static Weekdays ToFlag(this DayOfWeek day) => (Weekdays)(1 << day.IsoOffset());

    public static bool Contains(this Weekdays set, DayOfWeek day) => (set & day.ToFlag()) != 0;

    public static int Count(this Weekdays set) => System.Numerics.BitOperations.PopCount((uint)(set & Weekdays.All));

    /// <summary>Number of days in <paramref name="set"/> whose ISO offset is strictly below <paramref name="offset"/>.</summary>
    public static int CountBefore(this Weekdays set, int offset) =>
        System.Numerics.BitOperations.PopCount((uint)set & ((1u << offset) - 1));

    public static IEnumerable<DayOfWeek> Days(this Weekdays set)
    {
        for (var i = 0; i < 7; i++)
        {
            if (((int)set & (1 << i)) != 0)
            {
                yield return (DayOfWeek)((i + 1) % 7);
            }
        }
    }

    public static string ToShortString(this Weekdays set) => set switch
    {
        Weekdays.All => "every day",
        Weekdays.WorkWeek => "weekdays",
        Weekdays.Weekend => "weekends",
        _ => string.Join(", ", set.Days().Select(d => ShortNames[d.IsoOffset()])),
    };

    public static string ShortName(this DayOfWeek day) => ShortNames[day.IsoOffset()];
}
