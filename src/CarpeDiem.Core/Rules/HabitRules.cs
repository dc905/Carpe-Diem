using CarpeDiem.Core.Abstractions;
using CarpeDiem.Core.Models;

namespace CarpeDiem.Core.Rules;

/// <summary>Storage-independent habit logic, shared by every <see cref="IHabitService"/> implementation.</summary>
public static class HabitRules
{
    /// <summary>Upper bound for a day's amount (stored units: 1,000,000 mL, steps, etc.).</summary>
    public const int MaxCheckInsPerDay = 1_000_000;

    /// <summary>Column sizes in the database. Text is cut to fit before saving, so a long value can't fail a save.</summary>
    public const int MaxName = 200, MaxDescription = 2000, MaxIcon = 32, MaxGroup = 40, MaxUnit = 16;

    /// <summary>Trims text and fixes schedule values that don't make sense.</summary>
    public static Habit Sanitize(Habit habit)
    {
        habit.Name = Fit(habit.Name.Trim(), MaxName);
        habit.Description = string.IsNullOrWhiteSpace(habit.Description) ? null : Fit(habit.Description.Trim(), MaxDescription);
        habit.Icon = string.IsNullOrWhiteSpace(habit.Icon) ? "✨" : Fit(habit.Icon.Trim(), MaxIcon);
        habit.Recurrence = habit.Recurrence.Normalize() with { FromCompletion = false };
        habit.AutoCheckIn = AutoCheckIn.Normalize(habit.AutoCheckIn);
        habit.EndDate = habit.EndDate is { } end && end < habit.StartDate ? habit.StartDate : habit.EndDate;
        habit.Group = string.IsNullOrWhiteSpace(habit.Group) ? null : Fit(habit.Group.Trim(), MaxGroup);
        habit.Unit = string.IsNullOrWhiteSpace(habit.Unit) || habit.Unit.Trim() == "times" ? null : Fit(habit.Unit.Trim(), MaxUnit);
        habit.Color = System.Text.RegularExpressions.Regex.IsMatch(habit.Color ?? string.Empty, "^#[0-9a-fA-F]{6}$") ? habit.Color!.ToLowerInvariant() : "#e2673a";

        // Plain habits on specific weekdays are done once per day; measured ones keep their goal (e.g. 60 min on Mon/Wed).
        habit.TimesPerPeriod = habit.Recurrence.HasSpecificDays && habit.Unit is null ? 1 : Math.Clamp(habit.TimesPerPeriod, 1, MaxCheckInsPerDay);
        habit.Step = habit.Unit is null ? 1 : Math.Clamp(habit.Step, 1, habit.TimesPerPeriod);
        return habit;
    }

    /// <summary>Cuts text to at most <paramref name="max"/> UTF-16 units without splitting an emoji or accented letter.</summary>
    public static string Fit(string text, int max)
    {
        if (text.Length <= max)
        {
            return text;
        }

        var cut = 0;
        var elements = System.Globalization.StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext())
        {
            var end = elements.ElementIndex + elements.GetTextElement().Length;
            if (end > max)
            {
                break;
            }

            cut = end;
        }

        return text[..cut].TrimEnd();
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

    /// <summary>
    /// How a habit done over several days ("3× per week", "150 min per week") is going within its period.
    /// </summary>
    /// <param name="Flexible">The habit can be done on any day of a period longer than a day.</param>
    /// <param name="Remaining">What's still needed this period, in stored units.</param>
    /// <param name="DaysLeft">Days left in the period, today included.</param>
    /// <param name="Urgent">It has to happen today, or the period (and the streak) is lost.</param>
    public sealed record Pace(bool Flexible, int Remaining, int DaysLeft, bool Urgent);

    public static Pace PaceOf(Habit habit, HabitStatus status, DateOnly day)
    {
        var period = status.Period;
        var flexible = !habit.Recurrence.HasSpecificDays && period.Days > 1;
        var end = habit.EndDate is { } last && last < period.End ? last : period.End;
        var daysLeft = Math.Max(0, end.DayNumber - day.DayNumber + 1);
        var remaining = Math.Max(0, status.Target - status.Done);
        if (!flexible || remaining == 0 || status.Skipped || daysLeft == 0)
        {
            return new Pace(flexible, remaining, daysLeft, false);
        }

        // Plain habits: urgent when there are as many check-ins left as days. Measured ones: on the last day.
        var urgent = habit.Unit is null ? remaining >= daysLeft : daysLeft == 1;
        return new Pace(true, remaining, daysLeft, urgent);
    }

    /// <summary>The earliest date whose check-ins are needed to build <see cref="Status"/> and the 7-day strip.</summary>
    public static DateOnly WindowStart(Habit habit, DateOnly today)
    {
        var periodStart = habit.Schedule.PeriodContaining(today).Start;
        var weekStart = today.AddDays(-6);
        return periodStart < weekStart ? periodStart : weekStart;
    }
}
