using CarpeDiem.Core.Models;
using CarpeDiem.Core.Scheduling;

namespace CarpeDiem.Core.Rules;

public sealed record HabitWeek(Guid Id, string Name, string Icon, int Scheduled, int Done, int Streak, int Best, bool HasReminder)
{
    public double Rate => Scheduled == 0 ? 0 : (double)Done / Scheduled;
}

/// <summary>A week at a glance: the numbers behind the weekly review, plus plain-language suggestions.</summary>
public sealed record WeeklySummary(
    DateOnly WeekStart,
    DateOnly WeekEnd,
    IReadOnlyList<HabitWeek> Habits,
    int TasksCompleted,
    int TasksOverdue,
    int FocusSessions,
    int FocusMinutes,
    double? MoodAverage,
    int MoodDays,
    DayOfWeek? Strongest,
    DayOfWeek? Weakest,
    IReadOnlyList<string> Suggestions)
{
    public double HabitRate => Habits.Sum(h => h.Scheduled) is var s and > 0 ? (double)Habits.Sum(h => h.Done) / s : 0;

    /// <summary>
    /// Builds the summary from one week of data. Only day-based habits (daily or specific weekdays)
    /// are counted per day; weekly/monthly habits are counted as one period.
    /// </summary>
    public static WeeklySummary Build(
        DateOnly weekStart,
        DateOnly weekEnd,
        IReadOnlyList<Habit> habits,
        IReadOnlyDictionary<Guid, IReadOnlyDictionary<DateOnly, int>> entries,
        int tasksCompleted,
        int tasksOverdue,
        IReadOnlyList<FocusSession> focus,
        IReadOnlyList<DailyEntry> journal,
        DateOnly today)
    {
        IReadOnlyDictionary<DateOnly, int> none = new Dictionary<DateOnly, int>();
        var weeks = new List<HabitWeek>();

        foreach (var habit in habits.Where(h => !h.IsArchived))
        {
            var schedule = habit.Schedule;
            var mine = entries.GetValueOrDefault(habit.Id) ?? none;
            int scheduled = 0, done = 0;

            if (Insights.IsDayBased(habit))
            {
                var target = habit.Recurrence.HasSpecificDays && habit.Unit is null ? 1 : habit.TimesPerPeriod;
                for (var day = weekStart; day <= weekEnd; day = day.AddDays(1))
                {
                    if (!schedule.IsScheduled(day))
                    {
                        continue;
                    }

                    scheduled++;
                    done += mine.GetValueOrDefault(day) >= target ? 1 : 0;
                }
            }
            else if (weekEnd >= habit.StartDate)
            {
                // One period: did the week's check-ins reach the target of the period containing it?
                var period = schedule.PeriodContaining(weekEnd);
                var count = mine.Where(e => period.Contains(e.Key)).Sum(e => e.Value);
                scheduled = 1;
                done = count >= schedule.TimesPerPeriod ? 1 : 0;
            }

            if (scheduled > 0)
            {
                weeks.Add(new HabitWeek(habit.Id, habit.Name, habit.Icon, scheduled, done, habit.EffectiveStreak(today), habit.BestStreak, habit.ReminderTime is not null));
            }
        }

        var report = Insights.Build(habits, entries, weekStart, weekEnd, weekStart);
        var moods = journal.Where(j => j.Mood is not null && j.Date >= weekStart && j.Date <= weekEnd).Select(j => j.Mood!.Value).ToList();
        var finished = focus.Where(f => f.EndedAt is not null).ToList();
        var focusMinutes = (int)Math.Round(finished.Sum(f => (f.EndedAt!.Value - f.StartedAt).TotalMinutes));

        var summary = new WeeklySummary(
            weekStart,
            weekEnd,
            weeks.OrderByDescending(w => w.Rate).ThenBy(w => w.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            tasksCompleted,
            tasksOverdue,
            finished.Count,
            focusMinutes,
            moods.Count == 0 ? null : moods.Average(),
            moods.Count,
            report.Strongest,
            report.Weakest,
            []);

        return summary with { Suggestions = Suggest(summary) };
    }

    private static List<string> Suggest(WeeklySummary s)
    {
        var tips = new List<string>();

        var protect = s.Habits.Where(h => h.Streak >= 7).OrderByDescending(h => h.Streak).FirstOrDefault();
        if (protect is not null)
        {
            tips.Add($"{protect.Name} is on a {protect.Streak}-day streak. Protect it: do it early on busy days.");
        }

        var struggling = s.Habits.Where(h => h.Scheduled >= 3 && h.Rate < 0.6).OrderBy(h => h.Rate).FirstOrDefault();
        if (struggling is not null)
        {
            tips.Add(struggling.HasReminder
                ? $"{struggling.Name} happened {struggling.Done} of {struggling.Scheduled} times. Try a smaller version so it's easy to start."
                : $"{struggling.Name} happened {struggling.Done} of {struggling.Scheduled} times. A reminder at a fixed time could help.");
        }

        if (s.Weakest is { } weak && s.Strongest is { } strong)
        {
            tips.Add($"{weak}s are your toughest day and {strong}s your best. Plan something lighter for {weak}s.");
        }

        if (s.TasksOverdue >= 3)
        {
            tips.Add($"You have {s.TasksOverdue} overdue tasks. Reschedule what still matters and delete the rest.");
        }

        if (s.FocusSessions == 0)
        {
            tips.Add("No focus sessions this week. Try one 25-minute block on your hardest task.");
        }

        if (tips.Count == 0)
        {
            tips.Add("A solid week. Keep the same rhythm next week.");
        }

        return tips;
    }
}
