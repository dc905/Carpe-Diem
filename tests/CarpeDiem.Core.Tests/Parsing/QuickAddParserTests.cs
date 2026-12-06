using CarpeDiem.Core.Models;
using CarpeDiem.Core.Parsing;
using CarpeDiem.Core.Scheduling;

namespace CarpeDiem.Core.Tests.Parsing;

public class QuickAddParserTests
{
    // Sunday, December 6, 2026
    private static readonly DateOnly Today = new(2026, 12, 6);

    [Fact]
    public void Plain_text_is_just_a_title()
    {
        var draft = QuickAddParser.ParseTask("Buy groceries", Today);

        Assert.Equal("Buy groceries", draft.Title);
        Assert.Null(draft.DueDate);
        Assert.Null(draft.Priority);
        Assert.Empty(draft.Labels);
    }

    [Fact]
    public void Full_todoist_style_line()
    {
        var draft = QuickAddParser.ParseTask("Submit COMP 346 lab tomorrow at 5pm p1 #school @urgent", Today);

        Assert.Equal("Submit COMP 346 lab", draft.Title);
        Assert.Equal(new DateOnly(2026, 12, 7), draft.DueDate);
        Assert.Equal(new TimeOnly(17, 0), draft.DueTime);
        Assert.Equal(Priority.P1, draft.Priority);
        Assert.Equal("school", draft.Project);
        Assert.Equal("urgent", Assert.Single(draft.Labels));
    }

    [Theory]
    [InlineData("call mom today", 2026, 12, 6)]
    [InlineData("call mom tmr", 2026, 12, 7)]
    [InlineData("call mom yesterday", 2026, 12, 5)]
    [InlineData("call mom friday", 2026, 12, 11)]
    [InlineData("call mom on fri", 2026, 12, 11)]
    [InlineData("call mom sunday", 2026, 12, 6)]
    [InlineData("call mom next monday", 2026, 12, 7)] // Sunday: next week starts tomorrow
    [InlineData("call mom next week", 2026, 12, 7)]
    [InlineData("call mom next month", 2027, 1, 1)]
    [InlineData("call mom in 3 days", 2026, 12, 9)]
    [InlineData("call mom in 2 weeks", 2026, 12, 20)]
    [InlineData("call mom dec 25", 2026, 12, 25)]
    [InlineData("call mom 25th of december", 2026, 12, 25)]
    [InlineData("call mom jan 3", 2027, 1, 3)]
    [InlineData("call mom nov 1", 2027, 11, 1)]
    [InlineData("call mom march 4 2028", 2028, 3, 4)]
    [InlineData("call mom 2027-02-14", 2027, 2, 14)]
    public void Understands_dates(string input, int y, int m, int d)
    {
        var draft = QuickAddParser.ParseTask(input, Today);

        Assert.Equal("call mom", draft.Title);
        Assert.Equal(new DateOnly(y, m, d), draft.DueDate);
    }

    [Theory]
    [InlineData("meeting at 9am", 9, 0)]
    [InlineData("meeting 5:30pm", 17, 30)]
    [InlineData("meeting at 17:45", 17, 45)]
    [InlineData("meeting 12pm", 12, 0)]
    [InlineData("meeting 12am", 0, 0)]
    [InlineData("meeting at 8 pm", 20, 0)]
    public void Understands_times_and_defaults_to_today(string input, int h, int m)
    {
        var draft = QuickAddParser.ParseTask(input, Today);

        Assert.Equal("meeting", draft.Title);
        Assert.Equal(new TimeOnly(h, m), draft.DueTime);
        Assert.Equal(Today, draft.DueDate);
    }

    [Fact]
    public void Numbers_that_are_not_dates_or_times_stay_in_the_title()
    {
        var draft = QuickAddParser.ParseTask("Read chapter 5 of SOEN 363 notes", Today);

        Assert.Equal("Read chapter 5 of SOEN 363 notes", draft.Title);
        Assert.Null(draft.DueDate);
        Assert.Null(draft.DueTime);
    }

    [Fact]
    public void Words_that_only_look_like_keywords_stay_in_the_title()
    {
        var draft = QuickAddParser.ParseTask("Look at notes on the next steps in C#", Today);

        Assert.Equal("Look at notes on the next steps in C#", draft.Title);
        Assert.Null(draft.DueDate);
    }

    [Fact]
    public void Quoted_text_is_never_parsed()
    {
        var draft = QuickAddParser.ParseTask("\"Monday meeting notes\" friday", Today);

        Assert.Equal("Monday meeting notes", draft.Title);
        Assert.Equal(new DateOnly(2026, 12, 11), draft.DueDate);
    }

    [Fact]
    public void Recurring_task_gets_a_first_due_date()
    {
        var draft = QuickAddParser.ParseTask("Take out trash every tue fri", Today);

        Assert.Equal("Take out trash", draft.Title);
        Assert.Equal(Recurrence.OnDays(Weekdays.Tuesday | Weekdays.Friday), draft.Recurrence);
        Assert.Equal(new DateOnly(2026, 12, 8), draft.DueDate);
    }

    [Fact]
    public void Monthly_task_pins_its_day()
    {
        var draft = QuickAddParser.ParseTask("Pay rent every month dec 31", Today);

        Assert.Equal("Pay rent", draft.Title);
        Assert.Equal(new DateOnly(2026, 12, 31), draft.DueDate);
        Assert.Equal(31, draft.Recurrence!.DayOfMonth);
    }

    [Theory]
    [InlineData("water plants every 3 days", "D3")]
    [InlineData("water plants every other week", "W2")]
    [InlineData("water plants every weekday", "W1:Mon,Tue,Wed,Thu,Fri")]
    [InlineData("water plants every 15th", "M1@15")]
    [InlineData("water plants every! 2 weeks", "W2!")]
    [InlineData("water plants daily", "D1")]
    [InlineData("water plants every mon, wed and fri", "W1:Mon,Wed,Fri")]
    [InlineData("water plants every month on the 15th", "M1@15")]
    [InlineData("water plants every 3 days after completion", "D3!")]
    public void Understands_recurrence(string input, string expected)
    {
        var draft = QuickAddParser.ParseTask(input, Today);

        Assert.Equal("water plants", draft.Title);
        Assert.Equal(expected, draft.Recurrence!.ToString());
    }

    [Fact]
    public void Habit_on_specific_days()
    {
        var draft = QuickAddParser.ParseHabit("Gym every mon wed thu");

        Assert.Equal("Gym", draft.Name);
        Assert.Equal(Recurrence.OnDays(Weekdays.Monday | Weekdays.Wednesday | Weekdays.Thursday), draft.Recurrence);
        Assert.Equal(1, draft.TimesPerPeriod);
    }

    [Theory]
    [InlineData("Read 3x/week", "Read", "W1", 3)]
    [InlineData("Read 3x a week", "Read", "W1", 3)]
    [InlineData("Read 3 times per week", "Read", "W1", 3)]
    [InlineData("Call dad twice a month", "Call dad", "M1", 2)]
    [InlineData("Drink water 8x", "Drink water", "D1", 8)]
    [InlineData("Drink water 8 times a day", "Drink water", "D1", 8)]
    [InlineData("Meditate", "Meditate", "D1", 1)]
    [InlineData("Deep clean every 2 weeks", "Deep clean", "W2", 1)]
    public void Habit_frequencies(string input, string name, string rule, int times)
    {
        var draft = QuickAddParser.ParseHabit(input);

        Assert.Equal(name, draft.Name);
        Assert.Equal(rule, draft.Recurrence.ToString());
        Assert.Equal(times, draft.TimesPerPeriod);
    }

    [Fact]
    public void Next_weekday_midweek_means_the_following_week()
    {
        var wednesday = new DateOnly(2026, 12, 9);
        var draft = QuickAddParser.ParseTask("standup next monday", wednesday);

        Assert.Equal(new DateOnly(2026, 12, 14), draft.DueDate);
    }

    [Theory]
    [InlineData("D1")]
    [InlineData("D3!")]
    [InlineData("W2")]
    [InlineData("W1:Mon,Wed,Thu")]
    [InlineData("W1:Mon,Tue,Wed,Thu,Fri")]
    [InlineData("M1@15")]
    [InlineData("M3@1")]
    [InlineData("Y1")]
    public void Describe_output_parses_back_to_the_same_rule(string stored)
    {
        var rule = Recurrence.Parse(stored);
        var draft = QuickAddParser.ParseTask("x " + rule.Describe(), Today);

        Assert.Equal(stored, draft.Recurrence!.ToString());
    }
}
