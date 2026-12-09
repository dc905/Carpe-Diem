using CarpeDiem.Core.Models;
using CarpeDiem.Core.Rules;
using CarpeDiem.Core.Scheduling;
using Xunit;

namespace CarpeDiem.Core.Tests.Rules;

public class HabitUnitsTests
{
    [Theory]
    [InlineData("L", 1500, "1.5 L")]
    [InlineData("L", 2000, "2 L")]
    [InlineData("L", 250, "0.25 L")]
    [InlineData("steps", 8000, "8,000 steps")]
    [InlineData("h", 90, "1.5 h")]
    [InlineData(null, 3, "3×")]
    [InlineData("pushups", 40, "40 pushups")]
    public void Formats_amounts(string? unit, int stored, string expected) => Assert.Equal(expected, HabitUnits.Format(stored, HabitUnits.Of(unit)));

    [Theory]
    [InlineData("L", "1.5", 1500)]
    [InlineData("L", "1,5", 1500)]
    [InlineData("steps", "8,000", 8000)]
    [InlineData("steps", "8 000", 8000)]
    [InlineData("min", "45", 45)]
    [InlineData("h", "0.5", 30)]
    public void Parses_amounts(string unit, string text, int expected) => Assert.Equal(expected, HabitUnits.Parse(text, HabitUnits.Of(unit)));

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("-3")]
    public void Rejects_bad_amounts(string text) => Assert.Null(HabitUnits.Parse(text, HabitUnits.Of("L")));

    [Fact]
    public void Describes_goals_with_units()
    {
        var water = new Habit { Name = "Water", Unit = "L", TimesPerPeriod = 2000, Step = 250 };
        Assert.Equal("2 L per day", HabitUnits.Describe(water));
        Assert.False(HabitUnits.IsSingleStep(water));

        var gym = HabitRules.Sanitize(new Habit { Name = "Gym", Unit = "min", TimesPerPeriod = 60, Step = 60, Recurrence = Recurrence.OnDays(Weekdays.Monday | Weekdays.Wednesday) });
        Assert.Equal(60, gym.TimesPerPeriod); // measured habits keep their goal on specific days
        Assert.True(HabitUnits.IsSingleStep(gym));

        var plain = HabitRules.Sanitize(new Habit { Name = "Read", TimesPerPeriod = 1, Step = 50 });
        Assert.Equal(1, plain.Step);
        Assert.Equal("Every day", HabitUnits.Describe(plain));
    }

    [Fact]
    public void Sanitize_cleans_group_unit_and_colour()
    {
        var habit = HabitRules.Sanitize(new Habit { Name = " Water ", Group = "  Health ", Unit = " times ", Color = "red" });
        Assert.Equal("Health", habit.Group);
        Assert.Null(habit.Unit);
        Assert.Equal("#e2673a", habit.Color);
    }

    [Fact]
    public void Amount_goals_drive_streaks()
    {
        var today = new DateOnly(2026, 12, 8);
        var habit = new Habit { Name = "Water", Unit = "L", TimesPerPeriod = 2000, Step = 250, StartDate = today.AddDays(-3) };
        var entries = new Dictionary<DateOnly, int> { [today.AddDays(-2)] = 2000, [today.AddDays(-1)] = 2250, [today] = 1500 };
        var summary = StreakCalculator.Compute(habit.Schedule, entries, today);
        Assert.Equal(2, summary.Current); // today isn't done yet, but the streak is still alive
    }
}

public class FitTests
{
    [Fact]
    public void Cuts_text_without_splitting_emoji()
    {
        Assert.Equal("i:person-standing", HabitRules.Fit("i:person-standing", HabitRules.MaxIcon));
        Assert.Equal("abc", HabitRules.Fit("abcdef", 3));
        Assert.Equal("ab", HabitRules.Fit("ab👍🏽c", 4)); // the thumbs-up with skin tone is 4 units and doesn't fit after "ab"
        Assert.Equal("ab👍🏽", HabitRules.Fit("ab👍🏽c", 6));
    }

    [Fact]
    public void Every_long_field_fits_its_column()
    {
        var habit = HabitRules.Sanitize(new Habit
        {
            Name = new string('n', 300), Description = new string('d', 3000), Icon = new string('x', 50),
            Group = new string('g', 60), Unit = new string('u', 30),
        });
        Assert.Equal(HabitRules.MaxName, habit.Name.Length);
        Assert.Equal(HabitRules.MaxDescription, habit.Description!.Length);
        Assert.Equal(HabitRules.MaxIcon, habit.Icon.Length);
        Assert.Equal(HabitRules.MaxGroup, habit.Group!.Length);
        Assert.Equal(HabitRules.MaxUnit, habit.Unit!.Length);
    }
}

public class TaskLimitTests
{
    [Fact]
    public void Long_task_text_and_labels_fit_their_columns()
    {
        var task = TaskRules.Sanitize(new TodoTask
        {
            Title = new string('t', 900),
            Description = new string('d', 9000),
            Labels = Enumerable.Range(0, 100).Select(i => $"label{i}-" + new string('x', 70)).ToList(),
        });
        Assert.Equal(TaskRules.MaxTitle, task.Title.Length);
        Assert.Equal(TaskRules.MaxDescription, task.Description!.Length);
        Assert.All(task.Labels, l => Assert.True(l.Length <= TaskRules.MaxLabel));
        Assert.True(string.Join(",", task.Labels).Length <= TaskRules.MaxLabelsTotal);
        Assert.NotEmpty(task.Labels);
    }
}
