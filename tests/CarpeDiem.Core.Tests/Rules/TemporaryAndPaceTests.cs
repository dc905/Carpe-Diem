using CarpeDiem.Core.Models;
using CarpeDiem.Core.Rules;
using CarpeDiem.Core.Scheduling;
using Xunit;

namespace CarpeDiem.Core.Tests.Rules;

public class TemporaryAndPaceTests
{
    private static readonly DateOnly Monday = new(2026, 12, 7);

    [Fact]
    public void Temporary_habits_stop_being_due_and_keep_their_final_streak()
    {
        var habit = new Habit { Name = "Study", StartDate = Monday.AddDays(-4), EndDate = Monday };
        var entries = Enumerable.Range(0, 5).ToDictionary(i => Monday.AddDays(-i), _ => 1);

        var summary = StreakCalculator.Compute(habit.Schedule, entries, Monday.AddDays(10));
        Assert.Equal(5, summary.Current); // the streak isn't broken by the days after it ended
        habit.ApplyStats(summary);
        Assert.Equal(5, habit.EffectiveStreak(Monday.AddDays(30)));

        Assert.False(habit.Schedule.IsScheduled(Monday.AddDays(1)));
        Assert.True(habit.IsFinished(Monday.AddDays(1)));
        Assert.False(habit.IsFinished(Monday));
        Assert.False(HabitRules.Status(habit, new Dictionary<DateOnly, int>(), Monday.AddDays(2)).IsDueToday);
    }

    [Fact]
    public void Sanitize_never_ends_before_the_start()
    {
        var habit = HabitRules.Sanitize(new Habit { Name = "X", StartDate = Monday, EndDate = Monday.AddDays(-3) });
        Assert.Equal(Monday, habit.EndDate);
    }

    [Theory]
    // 3× per week, nothing done yet: relaxed on Monday (7 days left), urgent on Friday (3 left, 3 days).
    [InlineData(0, 0, false, 7)]
    [InlineData(4, 0, true, 3)]
    [InlineData(4, 1, false, 3)]
    [InlineData(6, 2, true, 1)]
    [InlineData(6, 3, false, 1)]
    public void Weekly_habits_become_urgent_only_when_needed(int dayOffset, int done, bool urgent, int daysLeft)
    {
        var habit = new Habit { Name = "Run", StartDate = Monday.AddDays(-14), Recurrence = new Recurrence(Frequency.Weekly, 1), TimesPerPeriod = 3 };
        var day = Monday.AddDays(dayOffset);
        var entries = Enumerable.Range(0, done).ToDictionary(i => Monday.AddDays(i), _ => 1);
        var pace = HabitRules.PaceOf(habit, HabitRules.Status(habit, entries, day), day);

        Assert.True(pace.Flexible);
        Assert.Equal(urgent, pace.Urgent);
        Assert.Equal(daysLeft, pace.DaysLeft);
    }

    [Fact]
    public void Daily_habits_are_not_flexible()
    {
        var habit = new Habit { Name = "Read", StartDate = Monday };
        Assert.False(HabitRules.PaceOf(habit, HabitRules.Status(habit, new Dictionary<DateOnly, int>(), Monday), Monday).Flexible);
    }
}
