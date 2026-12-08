using CarpeDiem.Core.Models;
using CarpeDiem.Core.Scheduling;

namespace CarpeDiem.Core.Rules;

/// <summary>How often scheduled days were completed.</summary>
public sealed record DayTally(int Scheduled, int Done)
{
    public double Rate => Scheduled == 0 ? 0 : (double)Done / Scheduled;

    public DayTally Add(bool done) => new(Scheduled + 1, Done + (done ? 1 : 0));
}

public sealed record HabitWeekdays(Habit Habit, IReadOnlyDictionary<DayOfWeek, DayTally> ByWeekday);

public sealed record InsightReport(
    IReadOnlyDictionary<DayOfWeek, DayTally> ByWeekday,
    IReadOnlyList<(DateOnly WeekStart, DayTally Tally)> Weeks,
    IReadOnlyList<HabitWeekdays> Habits,
    DayOfWeek? Strongest,
    DayOfWeek? Weakest,
    int PerfectDays);

/// <summary>
/// Patterns across day-based habits (daily or specific weekdays): which weekdays you keep up
/// and which you tend to miss, plus a weekly trend. Pure and single-pass over the days in range.
/// </summary>
public static class Insights
{
    /// <summary>Days needed per weekday before we call it a strongest/weakest day.</summary>
    public const int MinimumSample = 3;

    public static bool IsDayBased(Habit habit) =>
        habit.Recurrence.HasSpecificDays || habit.Recurrence is { Frequency: Frequency.Daily, Interval: 1 };

    /// <param name="habits">Habits to analyse; only day-based ones are used.</param>
    /// <param name="entries">Check-ins per habit (from <c>GetAllEntriesAsync</c>).</param>
    /// <param name="from">First day to include.</param>
    /// <param name="to">Last day to include (usually yesterday, so today's unfinished habits don't count as misses).</param>
    /// <param name="perfectFrom">Count "perfect days" (every scheduled habit done) from this day.</param>
    public static InsightReport Build(
        IReadOnlyList<Habit> habits,
        IReadOnlyDictionary<Guid, IReadOnlyDictionary<DateOnly, int>> entries,
        DateOnly from,
        DateOnly to,
        DateOnly perfectFrom)
    {
        var dayBased = habits.Where(h => !h.IsArchived && IsDayBased(h)).ToList();
        var schedules = dayBased.ToDictionary(h => h.Id, h => h.Schedule);
        IReadOnlyDictionary<DateOnly, int> none = new Dictionary<DateOnly, int>();

        var overall = new Dictionary<DayOfWeek, DayTally>();
        var perHabit = dayBased.ToDictionary(h => h.Id, _ => new Dictionary<DayOfWeek, DayTally>());
        var weeks = new SortedDictionary<DateOnly, DayTally>();
        var perfect = 0;

        for (var day = from; day <= to; day = day.AddDays(1))
        {
            var scheduledToday = 0;
            var doneToday = 0;

            foreach (var habit in dayBased)
            {
                if (!schedules[habit.Id].IsScheduled(day))
                {
                    continue;
                }

                var target = habit.Recurrence.HasSpecificDays && habit.Unit is null ? 1 : habit.TimesPerPeriod;
                var done = (entries.GetValueOrDefault(habit.Id) ?? none).GetValueOrDefault(day) >= target;

                overall[day.DayOfWeek] = overall.GetValueOrDefault(day.DayOfWeek, new DayTally(0, 0)).Add(done);
                perHabit[habit.Id][day.DayOfWeek] = perHabit[habit.Id].GetValueOrDefault(day.DayOfWeek, new DayTally(0, 0)).Add(done);

                var week = day.StartOfWeek();
                weeks[week] = weeks.GetValueOrDefault(week, new DayTally(0, 0)).Add(done);

                scheduledToday++;
                doneToday += done ? 1 : 0;
            }

            if (day >= perfectFrom && scheduledToday > 0 && doneToday == scheduledToday)
            {
                perfect++;
            }
        }

        var ranked = overall.Where(d => d.Value.Scheduled >= MinimumSample).OrderByDescending(d => d.Value.Rate).ToList();
        DayOfWeek? strongest = ranked.Count >= 2 ? ranked[0].Key : null;
        DayOfWeek? weakest = ranked.Count >= 2 && ranked[^1].Value.Rate < ranked[0].Value.Rate ? ranked[^1].Key : null;

        return new InsightReport(
            overall,
            weeks.Select(w => (w.Key, w.Value)).ToList(),
            dayBased.Select(h => new HabitWeekdays(h, perHabit[h.Id])).ToList(),
            strongest,
            weakest,
            perfect);
    }
}
