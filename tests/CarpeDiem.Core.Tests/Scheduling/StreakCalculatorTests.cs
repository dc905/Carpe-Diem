using CarpeDiem.Core.Scheduling;

namespace CarpeDiem.Core.Tests.Scheduling;

public class StreakCalculatorTests
{
    // 2026-11-30 is a Monday.
    private static readonly DateOnly Start = new(2026, 11, 30);

    private static DateOnly Day(int offset) => Start.AddDays(offset);

    private static IEnumerable<KeyValuePair<DateOnly, int>> Done(params int[] offsets) =>
        offsets.Select(o => new KeyValuePair<DateOnly, int>(Day(o), 1));

    [Fact]
    public void Daily_streak_counts_consecutive_days()
    {
        var schedule = new HabitSchedule(Recurrence.Daily, Start);
        var summary = StreakCalculator.Compute(schedule, Done(0, 1, 2, 3), today: Day(3));

        Assert.Equal(4, summary.Current);
        Assert.Equal(4, summary.Best);
    }

    [Fact]
    public void Unfinished_today_does_not_break_the_streak()
    {
        var schedule = new HabitSchedule(Recurrence.Daily, Start);
        var summary = StreakCalculator.Compute(schedule, Done(0, 1, 2), today: Day(3));

        Assert.Equal(3, summary.Current);
        Assert.Equal(0, summary.CurrentPeriodCount);
    }

    [Fact]
    public void Missed_day_resets_current_but_keeps_best()
    {
        var schedule = new HabitSchedule(Recurrence.Daily, Start);
        var summary = StreakCalculator.Compute(schedule, Done(0, 1, 2, 3, 5, 6), today: Day(6));

        Assert.Equal(2, summary.Current);
        Assert.Equal(4, summary.Best);
    }

    [Fact]
    public void Specific_days_ignore_unscheduled_days()
    {
        // Mon, Wed, Thu habit. Done every scheduled day for two weeks; nothing on the other days.
        var schedule = new HabitSchedule(Recurrence.OnDays(Weekdays.Monday | Weekdays.Wednesday | Weekdays.Thursday), Start);
        var summary = StreakCalculator.Compute(schedule, Done(0, 2, 3, 7, 9, 10), today: Day(13)); // Sunday

        Assert.Equal(6, summary.Current);
    }

    [Fact]
    public void Specific_days_streak_breaks_on_a_missed_scheduled_day()
    {
        var schedule = new HabitSchedule(Recurrence.OnDays(Weekdays.Monday | Weekdays.Wednesday | Weekdays.Thursday), Start);
        var summary = StreakCalculator.Compute(schedule, Done(0, 2, 3, 9, 10), today: Day(10)); // skipped Monday Dec 7

        Assert.Equal(2, summary.Current);
        Assert.Equal(3, summary.Best);
    }

    [Fact]
    public void Times_per_week_needs_the_target_count()
    {
        var schedule = new HabitSchedule(Recurrence.Weekly, Start, timesPerPeriod: 3);

        // Week 1: 3 check-ins (complete). Week 2: 2 so far (in progress).
        var summary = StreakCalculator.Compute(schedule, Done(0, 2, 4, 7, 8), today: Day(9));

        Assert.Equal(1, summary.Current);
        Assert.Equal(2, summary.CurrentPeriodCount);
        Assert.Equal(new DateRange(Day(7), Day(13)), summary.CurrentPeriod);
    }

    [Fact]
    public void Multiple_check_ins_on_one_day_count_toward_the_target()
    {
        var schedule = new HabitSchedule(Recurrence.Daily, Start, timesPerPeriod: 8); // 8 glasses of water
        var checkIns = new[] { new KeyValuePair<DateOnly, int>(Day(0), 8), new KeyValuePair<DateOnly, int>(Day(1), 5) };

        var summary = StreakCalculator.Compute(schedule, checkIns, today: Day(1));

        Assert.Equal(1, summary.Current);
        Assert.Equal(5, summary.CurrentPeriodCount);
    }

    [Fact]
    public void Monthly_streak_spans_calendar_months()
    {
        var schedule = new HabitSchedule(Recurrence.Monthly, new DateOnly(2026, 9, 15));
        var checkIns = new[]
        {
            new KeyValuePair<DateOnly, int>(new DateOnly(2026, 9, 20), 1),
            new KeyValuePair<DateOnly, int>(new DateOnly(2026, 10, 1), 1),
            new KeyValuePair<DateOnly, int>(new DateOnly(2026, 11, 30), 1),
        };

        var summary = StreakCalculator.Compute(schedule, checkIns, today: new DateOnly(2026, 12, 6));

        Assert.Equal(3, summary.Current);
    }

    [Fact]
    public void Every_three_days_uses_three_day_blocks()
    {
        var schedule = new HabitSchedule(new Recurrence(Frequency.Daily, 3), Start);
        var summary = StreakCalculator.Compute(schedule, Done(2, 3, 8), today: Day(8));

        Assert.Equal(3, summary.Current); // blocks [0-2], [3-5], [6-8]
    }

    [Fact]
    public void Check_ins_before_the_start_date_are_ignored()
    {
        var schedule = new HabitSchedule(Recurrence.Daily, Start);
        var summary = StreakCalculator.Compute(schedule, Done(-2, -1, 0), today: Day(0));

        Assert.Equal(1, summary.Current);
        Assert.Equal(1, summary.TotalCheckIns);
    }

    [Fact]
    public void Completion_rate_uses_elapsed_periods()
    {
        var schedule = new HabitSchedule(Recurrence.Daily, Start);
        var summary = StreakCalculator.Compute(schedule, Done(0, 2), today: Day(3)); // days 0..2 elapsed, today pending

        Assert.Equal(2, summary.CompletedPeriods);
        Assert.Equal(3, summary.ElapsedPeriods);
        Assert.Equal(2.0 / 3, summary.CompletionRate, 5);
    }

    [Fact]
    public void Cached_streak_expires_after_a_missed_period()
    {
        var schedule = new HabitSchedule(Recurrence.Daily, Start);
        var summary = StreakCalculator.Compute(schedule, Done(0, 1, 2), today: Day(2));

        Assert.Equal(3, StreakCalculator.EffectiveStreak(schedule, summary.Current, summary.LastCompletedPeriod, Day(3)));
        Assert.Equal(0, StreakCalculator.EffectiveStreak(schedule, summary.Current, summary.LastCompletedPeriod, Day(4)));
    }

    [Fact]
    public void Period_index_maps_unscheduled_days_to_the_next_scheduled_day()
    {
        // Start on a Wednesday so the first week's Monday is skipped.
        var schedule = new HabitSchedule(Recurrence.OnDays(Weekdays.Monday | Weekdays.Friday), Start.AddDays(2));

        Assert.Equal(0, schedule.PeriodIndex(Day(4)));  // Fri
        Assert.Equal(1, schedule.PeriodIndex(Day(5)));  // Sat -> next Mon
        Assert.Equal(1, schedule.PeriodIndex(Day(7)));  // Mon
        Assert.Equal(DateRange.Single(Day(7)), schedule.PeriodRange(1));
        Assert.Equal(DateRange.Single(Day(11)), schedule.PeriodRange(2));
    }
}

public class SkipTests
{
    // 2026-11-30 is a Monday.
    private static readonly DateOnly Start = new(2026, 11, 30);

    private static DateOnly Day(int offset) => Start.AddDays(offset);

    private static IEnumerable<KeyValuePair<DateOnly, int>> Done(params int[] offsets) =>
        offsets.Select(o => new KeyValuePair<DateOnly, int>(Day(o), 1));

    [Fact]
    public void Skipped_day_bridges_the_streak_without_adding_to_it()
    {
        var schedule = new HabitSchedule(Recurrence.Daily, Start);
        var summary = StreakCalculator.Compute(schedule, Done(0, 1, 3, 4), Day(4), skips: [Day(2)]);

        Assert.Equal(4, summary.Current);
        Assert.Equal(4, summary.Best);
    }

    [Fact]
    public void Skipped_today_keeps_yesterdays_streak_alive_tomorrow()
    {
        var schedule = new HabitSchedule(Recurrence.Daily, Start);
        var summary = StreakCalculator.Compute(schedule, Done(0, 1), Day(2), skips: [Day(2)]);

        Assert.Equal(2, summary.Current);
        Assert.Equal(2, summary.LastCompletedPeriod);
        Assert.Equal(2, StreakCalculator.EffectiveStreak(schedule, summary.Current, summary.LastCompletedPeriod, Day(3)));
        Assert.Equal(0, StreakCalculator.EffectiveStreak(schedule, summary.Current, summary.LastCompletedPeriod, Day(4)));
    }

    [Fact]
    public void Skipped_days_are_left_out_of_the_completion_rate()
    {
        var schedule = new HabitSchedule(Recurrence.Daily, Start);
        var summary = StreakCalculator.Compute(schedule, Done(0, 1, 3), Day(4), skips: [Day(2)]);

        Assert.Equal(3, summary.CompletedPeriods);
        Assert.Equal(3, summary.ElapsedPeriods); // days 0,1,3 count; day 2 excused; today pending
        Assert.Equal(1.0, summary.CompletionRate, 5);
    }

    [Fact]
    public void A_skip_on_a_completed_day_changes_nothing()
    {
        var schedule = new HabitSchedule(Recurrence.Daily, Start);
        var summary = StreakCalculator.Compute(schedule, Done(0, 1, 2), Day(2), skips: [Day(1)]);

        Assert.Equal(3, summary.Current);
        Assert.Equal(3, summary.ElapsedPeriods);
    }

    [Fact]
    public void Skips_on_rest_days_and_in_the_future_are_ignored()
    {
        var schedule = new HabitSchedule(Recurrence.OnDays(Weekdays.Monday | Weekdays.Wednesday), Start);
        var summary = StreakCalculator.Compute(schedule, Done(0), Day(3), skips: [Day(1), Day(9)]);

        Assert.Equal(0, summary.Current); // Wednesday was missed and Tuesday's skip doesn't excuse it
    }
}
