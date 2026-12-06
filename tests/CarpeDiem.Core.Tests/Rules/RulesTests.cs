using CarpeDiem.Core.Models;
using CarpeDiem.Core.Rules;
using CarpeDiem.Core.Scheduling;

namespace CarpeDiem.Core.Tests.Rules;

public class RulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 6); // Sunday

    [Fact]
    public void Status_counts_only_the_current_period()
    {
        var habit = new Habit { Recurrence = Recurrence.Weekly, TimesPerPeriod = 3, StartDate = new DateOnly(2026, 11, 2) };
        var entries = new Dictionary<DateOnly, int>
        {
            [new DateOnly(2026, 11, 29)] = 1, // previous week
            [new DateOnly(2026, 11, 30)] = 1,
            [new DateOnly(2026, 12, 2)] = 2,
        };

        var status = HabitRules.Status(habit, entries, Today);

        Assert.Equal(3, status.Done);
        Assert.True(status.IsComplete);
        Assert.Equal(new DateRange(new DateOnly(2026, 11, 30), Today), status.Period);
    }

    [Fact]
    public void Window_covers_the_period_and_the_last_week()
    {
        var monthly = new Habit { Recurrence = Recurrence.Monthly, StartDate = new DateOnly(2026, 1, 1) };
        var daily = new Habit { Recurrence = Recurrence.Daily, StartDate = new DateOnly(2026, 1, 1) };

        Assert.Equal(new DateOnly(2026, 11, 30), HabitRules.WindowStart(monthly, Today)); // last 7 days reach back into November
        Assert.Equal(Today.AddDays(-6), HabitRules.WindowStart(daily, Today));
        Assert.Equal(new DateOnly(2026, 12, 1), HabitRules.WindowStart(monthly, new DateOnly(2026, 12, 20)));
    }

    [Fact]
    public void Sanitize_fixes_inconsistent_tasks()
    {
        var task = TaskRules.Sanitize(new TodoTask
        {
            Title = "  Pay rent ",
            Description = "   ",
            DueDate = new DateOnly(2026, 12, 31),
            Recurrence = new Recurrence(Frequency.Monthly),
            Labels = ["@bills", "Bills", ""],
        });

        Assert.Equal("Pay rent", task.Title);
        Assert.Null(task.Description);
        Assert.Equal(31, task.Recurrence!.DayOfMonth);
        Assert.Equal("bills", Assert.Single(task.Labels));
    }

    [Fact]
    public void Sanitize_drops_a_time_without_a_date()
    {
        var task = TaskRules.Sanitize(new TodoTask { Title = "x", DueTime = new TimeOnly(9, 0) });

        Assert.Null(task.DueTime);
    }

    [Fact]
    public void Subtasks_and_plain_tasks_do_not_repeat()
    {
        Assert.Null(TaskRules.NextDueDate(new TodoTask { Title = "x", DueDate = Today }, Today));
        Assert.Null(TaskRules.NextDueDate(new TodoTask { Title = "x", DueDate = Today, Recurrence = Recurrence.Daily, ParentId = Guid.NewGuid() }, Today));
        Assert.Equal(Today.AddDays(7), TaskRules.NextDueDate(new TodoTask { Title = "x", DueDate = Today, Recurrence = Recurrence.Weekly }, Today));
    }

    [Fact]
    public void Search_matches_title_description_and_labels()
    {
        var task = new TodoTask { Title = "Lab report", Description = "COMP 346", Labels = ["school"] };

        Assert.True(TaskRules.Matches(task, "lab"));
        Assert.True(TaskRules.Matches(task, "346"));
        Assert.True(TaskRules.Matches(task, "SCHOOL"));
        Assert.False(TaskRules.Matches(task, "gym"));
    }
}
