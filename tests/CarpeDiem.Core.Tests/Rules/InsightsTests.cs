using CarpeDiem.Core.Models;
using CarpeDiem.Core.Rules;
using CarpeDiem.Core.Scheduling;

namespace CarpeDiem.Core.Tests.Rules;

public class InsightsTests
{
    // 2026-11-02 is a Monday; four full weeks follow.
    private static readonly DateOnly Start = new(2026, 11, 2);

    [Fact]
    public void Finds_the_strongest_and_weakest_weekday()
    {
        var read = new Habit { Name = "Read", StartDate = Start };
        // Done every day except Sundays.
        var days = Enumerable.Range(0, 28).Select(Start.AddDays).Where(d => d.DayOfWeek != DayOfWeek.Sunday).ToDictionary(d => d, _ => 1);

        var report = Insights.Build([read], new Dictionary<Guid, IReadOnlyDictionary<DateOnly, int>> { [read.Id] = days }, Start, Start.AddDays(27), Start);

        Assert.Equal(DayOfWeek.Sunday, report.Weakest);
        Assert.NotNull(report.Strongest);
        Assert.Equal(0, report.ByWeekday[DayOfWeek.Sunday].Rate);
        Assert.Equal(1, report.ByWeekday[DayOfWeek.Monday].Rate);
        Assert.Equal(24, report.PerfectDays);
        Assert.Equal(4, report.Weeks.Count);
        Assert.Equal(new DayTally(7, 6), report.Weeks[0].Tally);
    }

    [Fact]
    public void Only_scheduled_days_of_day_based_habits_count()
    {
        var gym = new Habit { Name = "Gym", StartDate = Start, Recurrence = Recurrence.OnDays(Weekdays.Monday | Weekdays.Thursday) };
        var weekly = new Habit { Name = "Call dad", StartDate = Start, Recurrence = Recurrence.Weekly };
        var entries = new Dictionary<Guid, IReadOnlyDictionary<DateOnly, int>>
        {
            [gym.Id] = new Dictionary<DateOnly, int> { [Start] = 1 },
        };

        var report = Insights.Build([gym, weekly], entries, Start, Start.AddDays(6), Start);

        Assert.Single(report.Habits);
        Assert.Equal(new DayTally(1, 1), report.ByWeekday[DayOfWeek.Monday]);
        Assert.Equal(new DayTally(1, 0), report.ByWeekday[DayOfWeek.Thursday]);
        Assert.False(report.ByWeekday.ContainsKey(DayOfWeek.Tuesday));
        Assert.Equal(1, report.PerfectDays);
    }

    [Fact]
    public void Counted_habits_need_their_daily_target()
    {
        var water = new Habit { Name = "Water", StartDate = Start, TimesPerPeriod = 8 };
        var entries = new Dictionary<Guid, IReadOnlyDictionary<DateOnly, int>>
        {
            [water.Id] = new Dictionary<DateOnly, int> { [Start] = 8, [Start.AddDays(1)] = 5 },
        };

        var report = Insights.Build([water], entries, Start, Start.AddDays(1), Start);

        Assert.Equal(1, report.ByWeekday[DayOfWeek.Monday].Done);
        Assert.Equal(0, report.ByWeekday[DayOfWeek.Tuesday].Done);
    }

    [Fact]
    public void Too_little_data_names_no_strongest_day()
    {
        var read = new Habit { Name = "Read", StartDate = Start };
        var report = Insights.Build([read], new Dictionary<Guid, IReadOnlyDictionary<DateOnly, int>>(), Start, Start.AddDays(3), Start);

        Assert.Null(report.Strongest);
        Assert.Null(report.Weakest);
    }
}
