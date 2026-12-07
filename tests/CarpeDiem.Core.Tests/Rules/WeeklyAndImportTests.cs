using System.Text.Json;
using CarpeDiem.Core.Import;
using CarpeDiem.Core.Models;
using CarpeDiem.Core.Rules;
using CarpeDiem.Core.Scheduling;

namespace CarpeDiem.Core.Tests.Rules;

public class WeeklySummaryTests
{
    private static readonly DateOnly Monday = new(2026, 11, 30);

    [Fact]
    public void Counts_the_week_and_suggests_next_steps()
    {
        var read = new Habit { Name = "Read", StartDate = Monday.AddDays(-30), CurrentStreak = 9, LastCompletedPeriod = 36 };
        var gym = new Habit { Name = "Gym", StartDate = Monday.AddDays(-30), Recurrence = Recurrence.OnDays(Weekdays.Monday | Weekdays.Wednesday | Weekdays.Friday) };
        var entries = new Dictionary<Guid, IReadOnlyDictionary<DateOnly, int>>
        {
            [read.Id] = Enumerable.Range(0, 7).ToDictionary(i => Monday.AddDays(i), _ => 1),
            [gym.Id] = new Dictionary<DateOnly, int> { [Monday] = 1 },
        };
        var focus = new[] { new FocusSession { StartedAt = new DateTime(2026, 12, 1, 14, 0, 0), EndedAt = new DateTime(2026, 12, 1, 14, 50, 0), Completed = true } };
        var journal = new[] { new DailyEntry { Date = Monday, Mood = 4 }, new DailyEntry { Date = Monday.AddDays(1), Mood = 2 } };

        var summary = WeeklySummary.Build(Monday, Monday.AddDays(6), [read, gym], entries, 12, 4, focus, journal, Monday.AddDays(7));

        var readWeek = summary.Habits.Single(h => h.Name == "Read");
        var gymWeek = summary.Habits.Single(h => h.Name == "Gym");
        Assert.Equal((7, 7), (readWeek.Scheduled, readWeek.Done));
        Assert.Equal((3, 1), (gymWeek.Scheduled, gymWeek.Done));
        Assert.Equal(0.8, summary.HabitRate, 5);
        Assert.Equal(50, summary.FocusMinutes);
        Assert.Equal(3.0, summary.MoodAverage);
        Assert.Contains(summary.Suggestions, s => s.StartsWith("Gym happened 1 of 3 times. A reminder"));
        Assert.Contains(summary.Suggestions, s => s.StartsWith("You have 4 overdue tasks"));
    }
}

public class TodoistImportTests
{
    private static readonly TimeZoneInfo Toronto = TimeZoneInfo.FindSystemTimeZoneById("America/Toronto");

    private const string Sync = """
        {
          "projects": [
            { "id": "100", "name": "Inbox", "color": "grey", "inbox_project": true, "is_archived": false, "is_deleted": false },
            { "id": "200", "name": "School", "color": "berry_red", "is_archived": false, "is_deleted": false },
            { "id": "300", "name": "Old", "color": "blue", "is_archived": true, "is_deleted": false }
          ],
          "items": [
            { "id": "1", "content": "Submit [lab report](https://moodle.example/lab)", "description": "Section B", "project_id": "200", "parent_id": null,
              "priority": 4, "labels": ["urgent"], "checked": false, "is_deleted": false, "child_order": 1,
              "due": { "date": "2026-12-08T17:00:00", "string": "dec 8 5pm", "is_recurring": false } },
            { "id": "2", "content": "Write intro", "project_id": "200", "parent_id": "1", "priority": 1, "labels": [], "checked": false, "child_order": 1 },
            { "id": "3", "content": "Take out trash", "project_id": "100", "priority": 2, "labels": [], "checked": false, "child_order": 2,
              "due": { "date": "2026-12-08", "string": "every tue fri", "is_recurring": true } },
            { "id": "4", "content": "Done already", "project_id": "100", "priority": 1, "checked": true },
            { "id": "5", "content": "Call at fixed time", "project_id": "100", "priority": 3, "checked": false,
              "due": { "date": "2026-12-09T15:30:00Z", "string": "dec 9 10:30am", "is_recurring": false } }
          ]
        }
        """;

    [Fact]
    public void Maps_projects_tasks_priorities_dates_and_recurrence()
    {
        var (projects, tasks) = TodoistImport.Parse(JsonDocument.Parse(Sync).RootElement, new DateOnly(2026, 12, 7), Toronto);

        Assert.Equal(new[] { "Inbox", "School" }, projects.Select(p => p.Name));
        Assert.True(projects[0].IsInbox);
        Assert.Equal("#c2477a", projects[1].Color);

        Assert.Equal(4, tasks.Count);
        var lab = tasks.Single(t => t.SourceId == "1");
        Assert.Equal("Submit lab report", lab.Title);
        Assert.Equal("Section B\nhttps://moodle.example/lab", lab.Description);
        Assert.Equal(Priority.P1, lab.Priority);
        Assert.Equal((new DateOnly(2026, 12, 8), new TimeOnly(17, 0)), (lab.DueDate!.Value, lab.DueTime!.Value));
        Assert.Equal("urgent", Assert.Single(lab.Labels));

        Assert.Equal("1", tasks.Single(t => t.SourceId == "2").ParentSourceId);
        Assert.Equal("W1:Tue,Fri", tasks.Single(t => t.SourceId == "3").Recurrence!.ToString());
        Assert.Equal(Priority.P3, tasks.Single(t => t.SourceId == "3").Priority);
        Assert.Equal(new TimeOnly(10, 30), tasks.Single(t => t.SourceId == "5").DueTime);
    }
}
