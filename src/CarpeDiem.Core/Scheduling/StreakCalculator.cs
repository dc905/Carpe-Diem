namespace CarpeDiem.Core.Scheduling;

/// <summary>A snapshot of a habit's progress.</summary>
/// <param name="Current">Consecutive completed periods ending at the current (or previous) period.</param>
/// <param name="Best">Longest run of consecutive completed periods ever.</param>
/// <param name="LastCompletedPeriod">Index of the most recent period that keeps the streak alive (completed or excused by a skip), used to keep <see cref="Current"/> valid without reloading history.</param>
/// <param name="CompletedPeriods">Total number of completed periods.</param>
/// <param name="ElapsedPeriods">Periods that have fully passed, plus the current one if it's already completed.</param>
/// <param name="TotalCheckIns">Sum of all check-ins.</param>
/// <param name="CurrentPeriodCount">Check-ins inside the current period.</param>
/// <param name="CurrentPeriod">The dates of the current period.</param>
public sealed record StreakSummary(
    int Current,
    int Best,
    long? LastCompletedPeriod,
    int CompletedPeriods,
    long ElapsedPeriods,
    int TotalCheckIns,
    int CurrentPeriodCount,
    DateRange CurrentPeriod)
{
    /// <summary>Share of elapsed periods that were completed, between 0 and 1.</summary>
    public double CompletionRate => ElapsedPeriods <= 0 ? 0 : Math.Min(1, (double)CompletedPeriods / ElapsedPeriods);
}

public static class StreakCalculator
{
    /// <summary>
    /// Computes streaks in a single pass over the habit's check-ins: O(n) in the number of check-in days,
    /// independent of how many days have passed since the habit started.
    /// </summary>
    /// <param name="schedule">The habit's schedule.</param>
    /// <param name="checkIns">Check-ins as (date, count) pairs, in any order. Dates may repeat.</param>
    /// <param name="today">The current date in the user's time zone.</param>
    /// <param name="skips">
    /// Days marked as skipped (sick, travelling…). A period that contains a skip and isn't completed is
    /// <em>excused</em>: it neither breaks the streak nor adds to it, and doesn't count against the completion rate.
    /// </param>
    public static StreakSummary Compute(
        HabitSchedule schedule,
        IEnumerable<KeyValuePair<DateOnly, int>> checkIns,
        DateOnly today,
        IEnumerable<DateOnly>? skips = null)
    {
        today = schedule.Clamp(today); // a finished temporary habit keeps the streak it ended with
        var target = schedule.TimesPerPeriod;
        var perPeriod = new Dictionary<long, int>();
        var total = 0;

        foreach (var (date, count) in checkIns)
        {
            if (count <= 0 || !schedule.IsScheduled(date))
            {
                continue;
            }

            total += count;
            var index = schedule.PeriodIndex(date);
            perPeriod[index] = perPeriod.GetValueOrDefault(index) + count;
        }

        var currentIndex = Math.Max(0, schedule.PeriodIndex(today));
        var currentRange = schedule.PeriodRange(currentIndex);
        var currentCount = perPeriod.GetValueOrDefault(currentIndex);

        // Completed periods, ignoring anything logged in the future.
        var completed = perPeriod
            .Where(p => p.Value >= target && p.Key <= currentIndex)
            .Select(p => p.Key)
            .ToHashSet();

        var excused = (skips ?? [])
            .Where(d => d <= today && schedule.IsScheduled(d))
            .Select(schedule.PeriodIndex)
            .Where(i => !completed.Contains(i))
            .ToHashSet();

        bool Alive(long index) => completed.Contains(index) || excused.Contains(index);

        // Longest run of completed periods, where excused periods bridge the gaps.
        var best = 0;
        foreach (var index in completed.Concat(excused))
        {
            if (Alive(index - 1))
            {
                continue; // not the start of a run
            }

            var length = 0;
            for (var i = index; Alive(i); i++)
            {
                length += completed.Contains(i) ? 1 : 0;
            }

            best = Math.Max(best, length);
        }

        // An unfinished current period doesn't break the streak; it just hasn't been added yet.
        var cursor = Alive(currentIndex) ? currentIndex : currentIndex - 1;
        long? last = Alive(cursor) ? cursor : (completed.Count == 0 ? null : completed.Max());
        var current = 0;
        while (Alive(cursor))
        {
            current += completed.Contains(cursor) ? 1 : 0;
            cursor--;
        }

        var elapsed = Alive(currentIndex) ? currentIndex + 1 : currentIndex;
        elapsed -= excused.Count(i => i < elapsed);

        if (today < schedule.StartDate)
        {
            elapsed = 0;
        }

        return new StreakSummary(current, best, last, completed.Count, Math.Max(0, elapsed), total, currentCount, currentRange);
    }

    /// <summary>
    /// Returns a cached streak value adjusted for the passage of time, in O(1).
    /// A streak stays alive only while the last completed period is the current or the previous one.
    /// </summary>
    public static int EffectiveStreak(HabitSchedule schedule, int cachedStreak, long? lastCompletedPeriod, DateOnly today)
    {
        if (lastCompletedPeriod is null)
        {
            return 0;
        }

        var currentIndex = schedule.PeriodIndex(schedule.Clamp(today));
        return lastCompletedPeriod >= currentIndex - 1 ? cachedStreak : 0;
    }
}
