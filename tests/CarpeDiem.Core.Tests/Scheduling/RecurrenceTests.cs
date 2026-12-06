using CarpeDiem.Core.Scheduling;

namespace CarpeDiem.Core.Tests.Scheduling;

public class RecurrenceTests
{
    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    [Fact]
    public void Daily_with_interval_skips_days()
    {
        var rule = new Recurrence(Frequency.Daily, 3);
        Assert.Equal(D(2026, 12, 9), rule.NextAfter(D(2026, 12, 6)));
    }

    [Fact]
    public void Weekly_on_specific_days_picks_next_matching_day()
    {
        var rule = Recurrence.OnDays(Weekdays.Monday | Weekdays.Wednesday | Weekdays.Thursday);

        // 2026-12-07 is a Monday.
        Assert.Equal(D(2026, 12, 9), rule.NextAfter(D(2026, 12, 7)));  // Mon -> Wed
        Assert.Equal(D(2026, 12, 10), rule.NextAfter(D(2026, 12, 9))); // Wed -> Thu
        Assert.Equal(D(2026, 12, 14), rule.NextAfter(D(2026, 12, 10))); // Thu -> next Mon
    }

    [Fact]
    public void Biweekly_on_a_day_skips_the_off_week()
    {
        var rule = new Recurrence(Frequency.Weekly, 2, Weekdays.Monday);
        Assert.Equal(D(2026, 12, 21), rule.NextAfter(D(2026, 12, 7)));
    }

    [Fact]
    public void Monthly_keeps_the_preferred_day_after_a_short_month()
    {
        var rule = new Recurrence(Frequency.Monthly, DayOfMonth: 31);

        var feb = rule.NextAfter(D(2027, 1, 31));
        Assert.Equal(D(2027, 2, 28), feb);
        Assert.Equal(D(2027, 3, 31), rule.NextAfter(feb)); // no drift to the 28th
    }

    [Fact]
    public void First_on_or_after_finds_the_next_scheduled_weekday()
    {
        var rule = Recurrence.OnDays(Weekdays.Friday);
        Assert.Equal(D(2026, 12, 11), rule.FirstOnOrAfter(D(2026, 12, 6)));
        Assert.Equal(D(2026, 12, 11), rule.FirstOnOrAfter(D(2026, 12, 11)));
    }

    [Theory]
    [InlineData("D1")]
    [InlineData("D3")]
    [InlineData("W1:Mon,Wed,Thu")]
    [InlineData("W2")]
    [InlineData("M1@15")]
    [InlineData("Y1!")]
    public void Storage_format_round_trips(string text)
    {
        var parsed = Recurrence.Parse(text);
        Assert.Equal(text, parsed.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("X1")]
    [InlineData("D0")]
    [InlineData("W1:Funday")]
    public void Invalid_storage_format_is_rejected(string text)
    {
        Assert.False(Recurrence.TryParse(text, out _));
    }

    [Fact]
    public void Describe_reads_naturally()
    {
        Assert.Equal("Every day", Recurrence.Daily.Describe());
        Assert.Equal("Every other week", new Recurrence(Frequency.Weekly, 2).Describe());
        Assert.Equal("Every Mon, Wed", Recurrence.OnDays(Weekdays.Monday | Weekdays.Wednesday).Describe());
        Assert.Equal("Every month on the 1st", new Recurrence(Frequency.Monthly, DayOfMonth: 1).Describe());
    }
}
