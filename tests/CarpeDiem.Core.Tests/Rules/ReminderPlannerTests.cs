using CarpeDiem.Core.Abstractions;
using CarpeDiem.Core.Models;
using CarpeDiem.Core.Rules;
using CarpeDiem.Core.Scheduling;

namespace CarpeDiem.Core.Tests.Rules;

public class ReminderPlannerTests
{
    private static readonly DateOnly Today = new(2026, 12, 7); // Monday
    private static readonly UserPreferences NoBriefs = new() { MorningBriefTime = null, EveningCheckInTime = null, TaskReminderLeadMinutes = 10 };

    private static HabitOverview Habit(string name, TimeOnly? reminder, bool complete = false, bool skipped = false, bool due = true, int streak = 4)
    {
        var habit = new Habit { Name = name, Icon = "💪", ReminderTime = reminder, StartDate = Today.AddDays(-30) };
        var status = new HabitStatus(streak, complete ? 1 : 0, 1, due, DateRange.Single(Today), skipped);
        return new HabitOverview(habit, status, new Dictionary<DateOnly, int>());
    }

    private static DateTime At(int hour, int minute = 0) => Today.ToDateTime(new TimeOnly(hour, minute));

    [Fact]
    public void Habit_reminder_fires_at_its_time_while_not_done()
    {
        var gym = Habit("Gym", new TimeOnly(18, 0));

        Assert.Empty(ReminderPlanner.Plan(At(17, 59), [gym], [], NoBriefs, null, null));
        var reminder = Assert.Single(ReminderPlanner.Plan(At(18, 1), [gym], [], NoBriefs, null, null));
        Assert.Equal($"habit:{gym.Habit.Id}:2026-12-07", reminder.Key);
        Assert.Equal("💪 Gym", reminder.Message.Title);
        Assert.Contains("4-day streak", reminder.Message.Body);
        Assert.Empty(ReminderPlanner.Plan(At(19, 0), [gym], [], NoBriefs, null, null)); // too late
    }

    [Fact]
    public void Done_skipped_and_rest_day_habits_are_quiet()
    {
        var habits = new[]
        {
            Habit("Done", new TimeOnly(9, 0), complete: true),
            Habit("Skipped", new TimeOnly(9, 0), skipped: true),
            Habit("Rest", new TimeOnly(9, 0), due: false),
            Habit("No time", null),
        };

        Assert.Empty(ReminderPlanner.Plan(At(9, 5), habits, [], NoBriefs, null, null));
    }

    [Fact]
    public void Timed_tasks_remind_ahead_of_time()
    {
        var task = new TodoTask { Title = "Submit lab", DueDate = Today, DueTime = new TimeOnly(17, 0) };

        Assert.Empty(ReminderPlanner.Plan(At(16, 49), [], [task], NoBriefs, null, null));
        var reminder = Assert.Single(ReminderPlanner.Plan(At(16, 50), [], [task], NoBriefs, null, null));
        Assert.Equal("Submit lab", reminder.Message.Title);
        Assert.Equal("Due at 5 pm", reminder.Message.Body);
    }

    [Fact]
    public void Morning_brief_counts_what_is_due_and_evening_lists_open_habits()
    {
        var prefs = new UserPreferences { MorningBriefTime = new TimeOnly(8, 0), EveningCheckInTime = new TimeOnly(21, 0) };
        var habits = new[] { Habit("Read", null), Habit("Gym", null), Habit("Water", null, complete: true) };
        var tasks = new[] { new TodoTask { Title = "a", DueDate = Today }, new TodoTask { Title = "b", DueDate = Today.AddDays(-1) } };

        var morning = Assert.Single(ReminderPlanner.Plan(At(8, 2), habits, tasks, prefs, null, null));
        Assert.Equal("Today: 2 habits and 2 tasks.", morning.Message.Body);

        var evening = Assert.Single(ReminderPlanner.Plan(At(21, 0), habits, tasks, prefs, null, null));
        Assert.StartsWith("Still open: Read and Gym.", evening.Message.Body);
    }

    [Fact]
    public void Evening_check_in_is_skipped_when_everything_is_done_and_rated()
    {
        var prefs = new UserPreferences { MorningBriefTime = null, EveningCheckInTime = new TimeOnly(21, 0) };
        var habits = new[] { Habit("Read", null, complete: true) };

        Assert.Single(ReminderPlanner.Plan(At(21, 5), habits, [], prefs, null, null));
        Assert.Empty(ReminderPlanner.Plan(At(21, 5), habits, [], prefs, new DailyEntry { Mood = 4 }, null));
    }

    [Fact]
    public void Finished_focus_session_is_announced_once_by_key()
    {
        var session = new FocusSession { Label = "Deep work", PlannedMinutes = 50, StartedAt = At(14), EndedAt = At(14, 50), Completed = true };

        var reminder = Assert.Single(ReminderPlanner.Plan(At(14, 51), [], [], NoBriefs, null, session));
        Assert.Equal($"focus:{session.Id}", reminder.Key);
    }
}
