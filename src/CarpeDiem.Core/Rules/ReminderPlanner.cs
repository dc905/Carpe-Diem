using System.Globalization;
using CarpeDiem.Core.Abstractions;
using CarpeDiem.Core.Models;
using CarpeDiem.Core.Push;

namespace CarpeDiem.Core.Rules;

/// <summary>A notification that should go out now, with a key that makes sure it's only sent once.</summary>
public sealed record PlannedReminder(string Key, PushMessage Message);

/// <summary>
/// Decides which reminders are due for one user at one moment. Pure logic over the user's data,
/// so the background job stays tiny and this part is easy to reason about.
/// </summary>
public static class ReminderPlanner
{
    /// <summary>How late a reminder may still go out (covers restarts and a sleeping server).</summary>
    public static readonly TimeSpan GraceWindow = TimeSpan.FromMinutes(45);

    public static IReadOnlyList<PlannedReminder> Plan(
        DateTime localNow,
        IReadOnlyList<HabitOverview> habits,
        IReadOnlyList<TodoTask> dueToday,
        UserPreferences prefs,
        DailyEntry? todayEntry,
        FocusSession? endedFocus)
    {
        var today = DateOnly.FromDateTime(localNow);
        var result = new List<PlannedReminder>();

        bool InWindow(DateTime at) => localNow >= at && localNow - at <= GraceWindow;

        foreach (var overview in habits)
        {
            var habit = overview.Habit;
            if (habit.ReminderTime is not { } time || !overview.Status.IsDueToday || overview.Status.IsComplete || overview.Status.Skipped)
            {
                continue;
            }

            if (InWindow(today.ToDateTime(time)))
            {
                var streak = overview.Status.Streak;
                result.Add(new PlannedReminder(
                    $"habit:{habit.Id}:{today:yyyy-MM-dd}",
                    new PushMessage(
                        $"{HabitUnits.TextIcon(habit.Icon)}{habit.Name}",
                        streak > 1 ? $"Keep your {streak}-day streak going." : "A good moment to do it.",
                        $"/habits/{habit.Id}",
                        $"habit-{habit.Id}")));
            }
        }

        foreach (var task in dueToday)
        {
            if (task.IsCompleted || task.DueDate != today || task.DueTime is not { } due)
            {
                continue;
            }

            var at = today.ToDateTime(due).AddMinutes(-prefs.TaskReminderLeadMinutes);
            if (InWindow(at))
            {
                var when = prefs.TaskReminderLeadMinutes == 0 ? "Due now" : $"Due at {Time(due)}";
                result.Add(new PlannedReminder(
                    $"task:{task.Id}:{today:yyyy-MM-dd}:{due:HHmm}",
                    new PushMessage(task.Title, when, "/", $"task-{task.Id}")));
            }
        }

        if (prefs.MorningBriefTime is { } morning && InWindow(today.ToDateTime(morning)))
        {
            var habitsDue = habits.Count(h => h.Status.IsDueToday && !h.Status.IsComplete);
            var tasksDue = dueToday.Count(t => !t.IsCompleted && t.DueDate <= today);
            if (habitsDue + tasksDue > 0)
            {
                result.Add(new PlannedReminder(
                    $"morning:{today:yyyy-MM-dd}",
                    new PushMessage("Good morning ☀️", $"Today: {Plural(habitsDue, "habit")} and {Plural(tasksDue, "task")}.", "/", "morning")));
            }
        }

        if (prefs.EveningCheckInTime is { } evening && InWindow(today.ToDateTime(evening)))
        {
            var left = habits.Where(h => h.Status.IsDueToday && !h.Status.IsComplete && !h.Status.Skipped).ToList();
            var body = left.Count > 0
                ? $"Still open: {JoinNames(left.Take(3).Select(h => h.Habit.Name).ToList())}{(left.Count > 3 ? "…" : "")}. And how was your day?"
                : todayEntry?.Mood is null ? "All habits done 🎉 How was your day?" : null;
            if (body is not null)
            {
                result.Add(new PlannedReminder($"evening:{today:yyyy-MM-dd}", new PushMessage("Evening check-in 🌙", body, "/", "evening")));
            }
        }

        if (endedFocus is { Completed: true, EndedAt: { } } )
        {
            result.Add(new PlannedReminder(
                $"focus:{endedFocus.Id}",
                new PushMessage("Focus session done 🎉", $"{endedFocus.Label}: {endedFocus.PlannedMinutes} minutes. Take a break.", "/focus", "focus")));
        }

        return result;
    }

    private static string Time(TimeOnly time) =>
        (time.Minute == 0 ? time.ToString("h tt", CultureInfo.InvariantCulture) : time.ToString("h:mm tt", CultureInfo.InvariantCulture)).ToLowerInvariant();

    private static string Plural(int count, string word) => $"{count} {word}{(count == 1 ? "" : "s")}";

    private static string JoinNames(IReadOnlyList<string> names) => names.Count switch
    {
        0 => string.Empty,
        1 => names[0],
        _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1],
    };
}
