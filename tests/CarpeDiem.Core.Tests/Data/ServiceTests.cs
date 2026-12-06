using CarpeDiem.Core.Abstractions;
using CarpeDiem.Core.Models;
using CarpeDiem.Core.Scheduling;
using CarpeDiem.Data;

namespace CarpeDiem.Core.Tests.Data;

internal sealed class FixedClock(DateTime now) : IClock
{
    public DateTime Now { get; set; } = now;
}

public class TaskServiceTests
{
    private static readonly DateOnly Today = new(2026, 12, 6);
    private static readonly DateTime Now = new(2026, 12, 6, 10, 0, 0);

    private readonly TaskService _tasks = new(new DataStore(path: null));

    [Fact]
    public void Completing_a_plain_task_closes_it_and_its_subtasks()
    {
        var parent = _tasks.Add(new TodoTask { Title = "Phase 2 report" });
        var child = _tasks.Add(new TodoTask { Title = "Write intro", ParentId = parent.Id });

        var next = _tasks.Complete(parent.Id, Now, Today);

        Assert.Null(next);
        Assert.True(_tasks.Get(parent.Id)!.IsCompleted);
        Assert.True(_tasks.Get(child.Id)!.IsCompleted);
        Assert.Single(_tasks.GetCompletions(Now.AddHours(-1)));
    }

    [Fact]
    public void Completing_a_recurring_task_moves_it_forward()
    {
        var task = _tasks.Add(new TodoTask
        {
            Title = "Take out trash",
            DueDate = Today,
            Recurrence = Recurrence.OnDays(Weekdays.Tuesday | Weekdays.Friday),
        });

        var next = _tasks.Complete(task.Id, Now, Today);

        Assert.Equal(new DateOnly(2026, 12, 8), next);
        var stored = _tasks.Get(task.Id)!;
        Assert.False(stored.IsCompleted);
        Assert.Equal(next, stored.DueDate);
        Assert.Single(_tasks.GetCompletions(DateTime.MinValue));
    }

    [Fact]
    public void Overdue_recurring_task_skips_to_the_next_future_date()
    {
        var task = _tasks.Add(new TodoTask { Title = "Stretch", DueDate = Today.AddDays(-5), Recurrence = Recurrence.Daily });

        Assert.Equal(Today.AddDays(1), _tasks.Complete(task.Id, Now, Today));
    }

    [Fact]
    public void Every_bang_counts_from_the_completion_date()
    {
        var rule = new Recurrence(Frequency.Daily, 3, FromCompletion: true);
        var task = _tasks.Add(new TodoTask { Title = "Water plants", DueDate = Today.AddDays(2), Recurrence = rule });

        Assert.Equal(Today.AddDays(3), _tasks.Complete(task.Id, Now, Today));
    }

    [Fact]
    public void Reopen_undoes_the_completion_record()
    {
        var task = _tasks.Add(new TodoTask { Title = "Email TA" });
        _tasks.Complete(task.Id, Now, Today);
        _tasks.Reopen(task.Id);

        Assert.False(_tasks.Get(task.Id)!.IsCompleted);
        Assert.Empty(_tasks.GetCompletions(DateTime.MinValue));
    }

    [Fact]
    public void Deleting_a_task_removes_nested_subtasks()
    {
        var parent = _tasks.Add(new TodoTask { Title = "Move" });
        var child = _tasks.Add(new TodoTask { Title = "Pack", ParentId = parent.Id });
        var grandchild = _tasks.Add(new TodoTask { Title = "Kitchen", ParentId = child.Id });

        _tasks.Delete(parent.Id);

        Assert.Null(_tasks.Get(child.Id));
        Assert.Null(_tasks.Get(grandchild.Id));
    }

    [Fact]
    public void Deleting_a_project_moves_its_tasks_to_the_inbox()
    {
        var school = _tasks.AddProject("School");
        var task = _tasks.Add(new TodoTask { Title = "Study", ProjectId = school.Id });

        _tasks.DeleteProject(school.Id);

        Assert.Null(_tasks.Get(task.Id)!.ProjectId);
        _tasks.CountOpenByProject(out var inbox);
        Assert.Equal(1, inbox);
    }

    [Fact]
    public void Query_sorts_by_date_then_time_then_priority()
    {
        _tasks.Add(new TodoTask { Title = "c", DueDate = Today, Priority = Priority.P4 });
        _tasks.Add(new TodoTask { Title = "b", DueDate = Today, Priority = Priority.P1 });
        _tasks.Add(new TodoTask { Title = "a", DueDate = Today, DueTime = new TimeOnly(9, 0) });
        _tasks.Add(new TodoTask { Title = "d", DueDate = Today.AddDays(1) });
        _tasks.Add(new TodoTask { Title = "e" });

        var titles = _tasks.Query(new TaskQuery()).Select(t => t.Title);

        Assert.Equal(new[] { "a", "b", "c", "d", "e" }, titles);
    }

    [Fact]
    public void Today_view_includes_overdue_tasks()
    {
        _tasks.Add(new TodoTask { Title = "late", DueDate = Today.AddDays(-2) });
        _tasks.Add(new TodoTask { Title = "now", DueDate = Today });
        _tasks.Add(new TodoTask { Title = "later", DueDate = Today.AddDays(2) });

        var titles = _tasks.Query(new TaskQuery { DueTo = Today }).Select(t => t.Title).ToList();

        Assert.Equal(new[] { "late", "now" }, titles);
        Assert.Equal(2, _tasks.CountDueBy(Today));
    }

    [Fact]
    public void Labels_are_normalized()
    {
        var task = _tasks.Add(new TodoTask { Title = "x", Labels = ["@urgent", "Urgent", " school "] });

        Assert.Equal(new[] { "urgent", "school" }, task.Labels);
    }
}

public class HabitServiceTests
{
    private static readonly DateOnly Monday = new(2026, 11, 30);

    private readonly FixedClock _clock = new(Monday.ToDateTime(new TimeOnly(8, 0)));
    private readonly HabitService _habits;

    public HabitServiceTests() => _habits = new HabitService(new DataStore(path: null), _clock);

    [Fact]
    public void Check_ins_refresh_the_cached_streak()
    {
        var habit = _habits.Create(new Habit { Name = "Read", StartDate = Monday });
        for (var i = 0; i < 3; i++)
        {
            _habits.AddCheckIns(habit.Id, Monday.AddDays(i), 1);
            _clock.Now = _clock.Now.AddDays(1); // live through each day
        }

        var stored = _habits.Get(habit.Id)!;

        Assert.Equal(3, stored.Stats.CurrentStreak);
        Assert.Equal(3, _habits.GetStatus(stored, Monday.AddDays(3)).Streak);
        Assert.Equal(0, _habits.GetStatus(stored, Monday.AddDays(4)).Streak); // a day was missed
    }

    [Fact]
    public void Status_counts_the_current_period()
    {
        var habit = _habits.Create(new Habit { Name = "Gym", StartDate = Monday, Recurrence = Recurrence.Weekly, TimesPerPeriod = 3 });
        _habits.AddCheckIns(habit.Id, Monday, 1);
        _habits.AddCheckIns(habit.Id, Monday.AddDays(2), 1);

        var status = _habits.GetStatus(_habits.Get(habit.Id)!, Monday.AddDays(3));

        Assert.Equal(2, status.Done);
        Assert.Equal(3, status.Target);
        Assert.False(status.IsComplete);
    }

    [Fact]
    public void Check_ins_never_go_negative()
    {
        var habit = _habits.Create(new Habit { Name = "Meditate", StartDate = Monday });
        _habits.AddCheckIns(habit.Id, Monday, -3);

        Assert.Equal(0, _habits.GetCount(habit.Id, Monday));
    }

    [Fact]
    public void Day_specific_habits_always_need_one_check_in()
    {
        var habit = _habits.Create(new Habit
        {
            Name = "Gym",
            Recurrence = Recurrence.OnDays(Weekdays.Monday | Weekdays.Wednesday),
            TimesPerPeriod = 5,
        });

        Assert.Equal(1, habit.TimesPerPeriod);
        Assert.Equal(Monday, habit.StartDate);
    }
}

public class DataStoreTests
{
    [Fact]
    public void Data_survives_a_restart()
    {
        var path = Path.Combine(Path.GetTempPath(), $"carpe-diem-{Guid.NewGuid():N}.json");
        var clock = new FixedClock(new DateTime(2026, 12, 6, 9, 0, 0));
        try
        {
            Guid habitId, taskId;
            using (var store = new DataStore(path))
            {
                var habits = new HabitService(store, clock);
                var tasks = new TaskService(store);

                habitId = habits.Create(new Habit { Name = "Gym", Recurrence = Recurrence.OnDays(Weekdays.Monday | Weekdays.Thursday) }).Id;
                habits.AddCheckIns(habitId, new DateOnly(2026, 12, 3), 1);

                var project = tasks.AddProject("School");
                taskId = tasks.Add(new TodoTask
                {
                    Title = "Pay rent",
                    ProjectId = project.Id,
                    DueDate = new DateOnly(2026, 12, 31),
                    DueTime = new TimeOnly(9, 30),
                    Priority = Priority.P2,
                    Recurrence = new Recurrence(Frequency.Monthly),
                    Labels = ["bills"],
                }).Id;
            }

            using var reopened = new DataStore(path);
            var habit = new HabitService(reopened, clock).Get(habitId)!;
            var task = new TaskService(reopened).Get(taskId)!;

            Assert.Equal("Gym", habit.Name);
            Assert.Equal("W1:Mon,Thu", habit.Recurrence.ToString());
            Assert.Equal(1, new HabitService(reopened, clock).GetCount(habitId, new DateOnly(2026, 12, 3)));
            Assert.Equal(Priority.P2, task.Priority);
            Assert.Equal(new TimeOnly(9, 30), task.DueTime);
            Assert.Equal("M1@31", task.Recurrence!.ToString());
            Assert.Equal("bills", Assert.Single(task.Labels));
            Assert.NotNull(task.ProjectId);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Unreadable_file_is_set_aside_instead_of_crashing()
    {
        var dir = Directory.CreateTempSubdirectory();
        var path = Path.Combine(dir.FullName, "data.json");
        File.WriteAllText(path, "{ not json");
        try
        {
            using var store = new DataStore(path);

            Assert.Empty(new TaskService(store).Query(new TaskQuery()));
            Assert.Single(Directory.GetFiles(dir.FullName, "data.json.unreadable-*"));
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }
}
