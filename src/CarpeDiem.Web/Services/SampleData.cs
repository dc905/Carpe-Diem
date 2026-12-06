using CarpeDiem.Core.Abstractions;
using CarpeDiem.Core.Models;
using CarpeDiem.Core.Scheduling;

namespace CarpeDiem.Web.Services;

/// <summary>Demo content: a handful of habits with realistic history and a few tasks.</summary>
public static class SampleData
{
    public static void Load(IHabitService habits, ITaskService tasks, DateOnly today)
    {
        var random = new Random(42);
        var start = today.AddDays(-60);

        (string Name, string Icon, string Color, Recurrence Rule, int Times, double Odds)[] samples =
        [
            ("Gym", "💪", "#e2673a", Recurrence.OnDays(Weekdays.Monday | Weekdays.Wednesday | Weekdays.Thursday), 1, 0.7),
            ("Read 20 minutes", "📚", "#4f7cac", Recurrence.Daily, 1, 0.75),
            ("Drink water", "💧", "#2a9d8f", Recurrence.Daily, 8, 0.9),
            ("Meditate", "🧘", "#7b61c4", Recurrence.Daily, 1, 0.6),
            ("LeetCode", "🧠", "#3d9970", Recurrence.Weekly, 3, 0.4),
            ("Call dad", "📞", "#d4a017", Recurrence.Weekly, 1, 0.12),
        ];

        foreach (var (name, icon, color, rule, times, odds) in samples)
        {
            var habit = habits.Create(new Habit { Name = name, Icon = icon, Color = color, Recurrence = rule, TimesPerPeriod = times, StartDate = start });
            var schedule = habit.Schedule;

            // Keep the last week perfect so the streaks have something to show.
            for (var day = start; day < today; day = day.AddDays(1))
            {
                if (!schedule.IsScheduled(day))
                {
                    continue;
                }

                var recent = day >= today.AddDays(-7) && rule.Frequency != Frequency.Weekly;
                if (recent || random.NextDouble() < odds)
                {
                    var count = times > 1 && rule.Frequency == Frequency.Daily
                        ? (recent ? times : random.Next(times / 2, times + 1))
                        : 1;
                    if (count > 0)
                    {
                        habits.SetCheckIns(habit.Id, day, count);
                    }
                }
            }
        }

        var school = tasks.FindProject("School") ?? tasks.AddProject("School", "#4f7cac");
        var home = tasks.FindProject("Home") ?? tasks.AddProject("Home", "#3d9970");

        var report = tasks.Add(new TodoTask { Title = "Phase 2 report", ProjectId = school.Id, DueDate = today.AddDays(4), Priority = Priority.P1, Labels = ["team"] });
        tasks.Add(new TodoTask { Title = "Write the results section", ParentId = report.Id });
        tasks.Add(new TodoTask { Title = "Proofread and submit", ParentId = report.Id });
        tasks.Add(new TodoTask { Title = "Review lecture notes for the final", ProjectId = school.Id, DueDate = today, Priority = Priority.P2 });
        tasks.Add(new TodoTask { Title = "Email TA about the midterm", ProjectId = school.Id, DueDate = today.AddDays(-1), Priority = Priority.P3 });
        tasks.Add(new TodoTask { Title = "Pay rent", ProjectId = home.Id, DueDate = today.StartOfMonth().AddMonths(1), Recurrence = new Recurrence(Frequency.Monthly, DayOfMonth: 1), Labels = ["bills"] });
        tasks.Add(new TodoTask { Title = "Take out the trash", ProjectId = home.Id, DueDate = Recurrence.OnDays(Weekdays.Tuesday | Weekdays.Friday).FirstOnOrAfter(today), Recurrence = Recurrence.OnDays(Weekdays.Tuesday | Weekdays.Friday) });
        tasks.Add(new TodoTask { Title = "Buy groceries", DueDate = today, DueTime = new TimeOnly(18, 0) });
        tasks.Add(new TodoTask { Title = "Book winter tire swap" });

        var now = today.ToDateTime(new TimeOnly(9, 0));
        foreach (var title in new[] { "Submit COMP 346 assignment", "Renew library books", "Clean the room" })
        {
            var done = tasks.Add(new TodoTask { Title = title, DueDate = today });
            tasks.Complete(done.Id, now, today);
        }
    }
}
