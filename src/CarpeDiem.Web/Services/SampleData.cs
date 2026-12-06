using CarpeDiem.Core.Abstractions;
using CarpeDiem.Core.Models;
using CarpeDiem.Core.Scheduling;

namespace CarpeDiem.Web.Services;

/// <summary>Demo content: a handful of habits with realistic history and a few tasks.</summary>
public static class SampleData
{
    public static async Task LoadAsync(IHabitService habits, ITaskService tasks, DateOnly today)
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
            var habit = await habits.CreateAsync(new Habit { Name = name, Icon = icon, Color = color, Recurrence = rule, TimesPerPeriod = times, StartDate = start });
            var schedule = habit.Schedule;
            var history = new Dictionary<DateOnly, int>();

            // Keep the last week perfect so the streaks have something to show.
            for (var day = start; day < today; day = day.AddDays(1))
            {
                if (!schedule.IsScheduled(day))
                {
                    continue;
                }

                var recent = day >= today.AddDays(-7) && (rule.Frequency != Frequency.Weekly || rule.HasSpecificDays);
                if (recent || random.NextDouble() < odds)
                {
                    var count = times > 1 && rule.Frequency == Frequency.Daily
                        ? (recent ? times : random.Next(times / 2, times + 1))
                        : 1;
                    if (count > 0)
                    {
                        history[day] = count;
                    }
                }
            }

            await habits.SetCheckInsAsync(habit.Id, history);
        }

        var school = await tasks.FindProjectAsync("School") ?? await tasks.AddProjectAsync("School", "#4f7cac");
        var home = await tasks.FindProjectAsync("Home") ?? await tasks.AddProjectAsync("Home", "#3d9970");

        var report = await tasks.AddAsync(new TodoTask { Title = "Phase 2 report", ProjectId = school.Id, DueDate = today.AddDays(4), Priority = Priority.P1, Labels = ["team"] });
        await tasks.AddAsync(new TodoTask { Title = "Write the results section", ParentId = report.Id });
        await tasks.AddAsync(new TodoTask { Title = "Proofread and submit", ParentId = report.Id });
        await tasks.AddAsync(new TodoTask { Title = "Review lecture notes for the final", ProjectId = school.Id, DueDate = today, Priority = Priority.P2 });
        await tasks.AddAsync(new TodoTask { Title = "Email TA about the midterm", ProjectId = school.Id, DueDate = today.AddDays(-1), Priority = Priority.P3 });
        await tasks.AddAsync(new TodoTask { Title = "Pay rent", ProjectId = home.Id, DueDate = today.StartOfMonth().AddMonths(1), Recurrence = new Recurrence(Frequency.Monthly, DayOfMonth: 1), Labels = ["bills"] });
        await tasks.AddAsync(new TodoTask { Title = "Take out the trash", ProjectId = home.Id, DueDate = Recurrence.OnDays(Weekdays.Tuesday | Weekdays.Friday).FirstOnOrAfter(today), Recurrence = Recurrence.OnDays(Weekdays.Tuesday | Weekdays.Friday) });
        await tasks.AddAsync(new TodoTask { Title = "Buy groceries", DueDate = today, DueTime = new TimeOnly(18, 0) });
        await tasks.AddAsync(new TodoTask { Title = "Book winter tire swap" });

        foreach (var title in new[] { "Submit COMP 346 assignment", "Renew library books", "Clean the room" })
        {
            var done = await tasks.AddAsync(new TodoTask { Title = title, DueDate = today });
            await tasks.CompleteAsync(done.Id);
        }
    }
}
