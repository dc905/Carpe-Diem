namespace CarpeDiem.Core.Scheduling;

/// <summary>
/// Turns a <see cref="Recurrence"/> into numbered <em>periods</em> a habit has to be completed in.
/// </summary>
/// <remarks>
/// <para>
/// Every period gets a sequential index (0, 1, 2, …) starting at the habit's start date, so a streak is
/// simply "how many consecutive indices were completed". All lookups are O(1) arithmetic: no loops over
/// history are needed to find which period a date belongs to.
/// </para>
/// <list type="bullet">
///   <item><c>Every day</c> / <c>every 3 days</c>: consecutive blocks of N days.</item>
///   <item><c>Every Mon, Wed, Thu</c>: each scheduled day is its own period; other days don't count against the streak.</item>
///   <item><c>3× per week</c>, <c>every 2 weeks</c>: Monday-based blocks of N weeks.</item>
///   <item><c>Monthly</c> / <c>yearly</c>: calendar months / years.</item>
/// </list>
/// </remarks>
public sealed class HabitSchedule
{
    public HabitSchedule(Recurrence recurrence, DateOnly startDate, int timesPerPeriod = 1, DateOnly? endDate = null)
    {
        EndDate = endDate is { } end && end >= startDate ? end : null;
        var normalized = recurrence.Normalize();
        // Day-specific habits are always weekly; "every 2 weeks on Monday" isn't meaningful for streaks.
        Recurrence = normalized.HasSpecificDays ? normalized with { Interval = 1 } : normalized;
        StartDate = startDate;
        TimesPerPeriod = Math.Max(1, timesPerPeriod);

        _origin = Recurrence.Frequency switch
        {
            Frequency.Weekly => startDate.StartOfWeek(),
            Frequency.Monthly => startDate.StartOfMonth(),
            Frequency.Yearly => new DateOnly(startDate.Year, 1, 1),
            _ => startDate,
        };

        if (Recurrence.HasSpecificDays)
        {
            _daysPerWeek = Recurrence.Days.Count();
            _skippedInFirstWeek = Recurrence.Days.CountBefore(startDate.DayNumber - _origin.DayNumber);
        }
    }

    private readonly DateOnly _origin;
    private readonly int _daysPerWeek;
    private readonly int _skippedInFirstWeek;

    public Recurrence Recurrence { get; }

    public DateOnly StartDate { get; }

    /// <summary>Last day of a temporary habit (e.g. "until the semester ends"), or null if it never ends.</summary>
    public DateOnly? EndDate { get; }

    /// <summary>The day streaks are measured at: today, or the end date once a temporary habit is over.</summary>
    public DateOnly Clamp(DateOnly today) => EndDate is { } end && today > end ? end : today;

    /// <summary>How many check-ins complete one period (e.g. 3 for "3× per week").</summary>
    public int TimesPerPeriod { get; }

    /// <summary>Whether <paramref name="date"/> is a day the habit can be done on.</summary>
    public bool IsScheduled(DateOnly date) =>
        date >= StartDate && (EndDate is null || date <= EndDate) && (!Recurrence.HasSpecificDays || Recurrence.Days.Contains(date.DayOfWeek));

    /// <summary>
    /// Index of the period containing <paramref name="date"/>. For day-specific habits an unscheduled date
    /// maps to the index of the next scheduled day. Dates before the start date return a negative number.
    /// </summary>
    public long PeriodIndex(DateOnly date)
    {
        if (date < StartDate)
        {
            return -1;
        }

        var interval = Recurrence.Interval;
        switch (Recurrence.Frequency)
        {
            case Frequency.Weekly when Recurrence.HasSpecificDays:
                var days = date.DayNumber - _origin.DayNumber;
                var weeks = days / 7;
                return (long)weeks * _daysPerWeek + Recurrence.Days.CountBefore(days % 7) - _skippedInFirstWeek;

            case Frequency.Daily:
                return (date.DayNumber - _origin.DayNumber) / interval;

            case Frequency.Weekly:
                return (date.DayNumber - _origin.DayNumber) / 7 / interval;

            case Frequency.Monthly:
                return date.MonthsSince(_origin) / interval;

            default:
                return (date.Year - _origin.Year) / interval;
        }
    }

    /// <summary>The calendar days covered by the period with the given index.</summary>
    public DateRange PeriodRange(long index)
    {
        var i = (int)Math.Max(0, index);
        var interval = Recurrence.Interval;
        switch (Recurrence.Frequency)
        {
            case Frequency.Weekly when Recurrence.HasSpecificDays:
                var target = i + _skippedInFirstWeek;
                var week = target / _daysPerWeek;
                var nth = target % _daysPerWeek;
                var day = Recurrence.Days.Days().ElementAt(nth);
                return DateRange.Single(_origin.AddDays(week * 7 + day.IsoOffset()));

            case Frequency.Daily:
                var start = _origin.AddDays(i * interval);
                return new DateRange(start, start.AddDays(interval - 1));

            case Frequency.Weekly:
                var weekStart = _origin.AddDays(i * interval * 7);
                return new DateRange(weekStart, weekStart.AddDays(interval * 7 - 1));

            case Frequency.Monthly:
                var monthStart = _origin.AddMonths(i * interval);
                return new DateRange(monthStart, monthStart.AddMonths(interval).AddDays(-1));

            default:
                var yearStart = _origin.AddYears(i * interval);
                return new DateRange(yearStart, yearStart.AddYears(interval).AddDays(-1));
        }
    }

    /// <summary>The period that <paramref name="date"/> falls in (or the next one, for unscheduled days).</summary>
    public DateRange PeriodContaining(DateOnly date) => PeriodRange(PeriodIndex(date));

    /// <summary>Short label for the schedule, e.g. "3× per week" or "Every Mon, Wed".</summary>
    public string Describe()
    {
        if (TimesPerPeriod <= 1)
        {
            return Recurrence.Describe();
        }

        var unit = Recurrence.Frequency switch
        {
            Frequency.Daily => "day",
            Frequency.Weekly => "week",
            Frequency.Monthly => "month",
            _ => "year",
        };

        return Recurrence.Interval == 1
            ? $"{TimesPerPeriod}× per {unit}"
            : $"{TimesPerPeriod}× every {Recurrence.Interval} {unit}s";
    }
}
