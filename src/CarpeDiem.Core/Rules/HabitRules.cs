using CarpeDiem.Core.Abstractions;
using CarpeDiem.Core.Models;

namespace CarpeDiem.Core.Rules;

/// <summary>Storage-independent habit logic, shared by every <see cref="IHabitService"/> implementation.</summary>
public static class HabitRules
{
    public const int MaxCheckInsPerDay = 999;

    /// <summary>Trims text and fixes schedule values that don't make sense.</summary>
    public static Habit Sanitize(Habit habit)
    {
        habit.Name = habit.Name.Trim();
        habit.Description = string.IsNullOrWhiteSpace(habit.Description) ? null : habit.Description.Trim();
        habit.Icon = string.IsNullOrWhiteSpace(habit.Icon) ? "✨" : habit.Icon.Trim();
        habit.Recurrence = habit.Recurrence.Normalize() with { FromCompletion = false };
        habit.AutoCheckIn = AutoCheckIn.Normalize(habit.AutoCheckIn);
        habit.TimesPerPeriod = habit.Recurrence.HasSpecificDays ? 1 : Math.Clamp(habit.TimesPerPeriod, 1, MaxCheckInsPerDay);
        return habit;
    }

    /// <summary>
    /// Builds the status shown in lists from the cached streak and the current period's check-ins.
    /// </summary>
    /// <param name="habit">The habit.</param>
    /// <param name="entries">Check-ins for (at least) the current period; extra dates are ignored.</param>
    /// <param name="today">Today in the user's time zone.</param>
    public static HabitStatus Status(Habit habit, IReadOnlyDictionary<DateOnly, int> entries, DateOnly today, IReadOnlySet<DateOnly>? skips = null)
    {
        var schedule = habit.Schedule;
        var period = schedule.PeriodContaining(today);
        var done = 0;
        foreach (var (date, count) in entries)
        {
            if (period.Contains(date))
            {
                done += count;
            }
        }

        var skipped = done < schedule.TimesPerPeriod && (skips?.Any(d => period.Contains(d) && d <= today) ?? false);
        return new HabitStatus(habit.EffectiveStreak(today), done, schedule.TimesPerPeriod, schedule.IsScheduled(today), period, skipped);
    }

    /// <summary>The earliest date whose check-ins are needed to build <see cref="Status"/> and the 7-day strip.</summary>
    public static DateOnly WindowStart(Habit habit, DateOnly today)
    {
        var periodStart = habit.Schedule.PeriodContaining(today).Start;
        var weekStart = today.AddDays(-6);
        return periodStart < weekStart ? periodStart : weekStart;
    }
}
