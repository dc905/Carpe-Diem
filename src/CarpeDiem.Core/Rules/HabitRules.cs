using CarpeDiem.Core.Abstractions;
using CarpeDiem.Core.Models;

namespace CarpeDiem.Core.Rules;

/// <summary>Storage-independent habit logic, shared by every <see cref="IHabitService"/> implementation.</summary>
public static class HabitRules
{
    /// <summary>Upper bound for a day's amount (stored units: 1,000,000 mL, steps, etc.).</summary>
    public const int MaxCheckInsPerDay = 1_000_000;

    /// <summary>Trims text and fixes schedule values that don't make sense.</summary>
    public static Habit Sanitize(Habit habit)
    {
        habit.Name = habit.Name.Trim();
        habit.Description = string.IsNullOrWhiteSpace(habit.Description) ? null : habit.Description.Trim();
        habit.Icon = string.IsNullOrWhiteSpace(habit.Icon) ? "✨" : habit.Icon.Trim();
        habit.Recurrence = habit.Recurrence.Normalize() with { FromCompletion = false };
        habit.AutoCheckIn = AutoCheckIn.Normalize(habit.AutoCheckIn);
        habit.Group = string.IsNullOrWhiteSpace(habit.Group) ? null : habit.Group.Trim()[..Math.Min(habit.Group.Trim().Length, 40)];
        habit.Unit = string.IsNullOrWhiteSpace(habit.Unit) || habit.Unit.Trim() == "times" ? null : habit.Unit.Trim()[..Math.Min(habit.Unit.Trim().Length, 16)];
        habit.Color = System.Text.RegularExpressions.Regex.IsMatch(habit.Color ?? string.Empty, "^#[0-9a-fA-F]{6}$") ? habit.Color!.ToLowerInvariant() : "#e2673a";

        // Plain habits on specific weekdays are done once per day; measured ones keep their goal (e.g. 60 min on Mon/Wed).
        habit.TimesPerPeriod = habit.Recurrence.HasSpecificDays && habit.Unit is null ? 1 : Math.Clamp(habit.TimesPerPeriod, 1, MaxCheckInsPerDay);
        habit.Step = habit.Unit is null ? 1 : Math.Clamp(habit.Step, 1, habit.TimesPerPeriod);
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
