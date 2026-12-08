using CarpeDiem.Core.Models;
using CarpeDiem.Core.Rules;
using Xunit;

namespace CarpeDiem.Core.Tests.Rules;

public class HabitMatcherTests
{
    private static readonly Habit[] Habits =
    [
        new() { Name = "Gym" },
        new() { Name = "Read 20 min" },
        new() { Name = "Drink water" },
        new() { Name = "Méditation" },
        new() { Name = "Go to the gym early" },
    ];

    [Theory]
    [InlineData("gym", "Gym")]
    [InlineData("Gym.", "Gym")]
    [InlineData("the reading one", "Read 20 min")]
    [InlineData("read", "Read 20 min")]
    [InlineData("water", "Drink water")]
    [InlineData("drink watr", "Drink water")]
    [InlineData("meditation", "Méditation")]
    [InlineData("check in my gym", "Gym")]
    [InlineData("gym early", "Go to the gym early")]
    public void Finds_the_intended_habit(string spoken, string expected) =>
        Assert.Equal(expected, HabitMatcher.Find(Habits, spoken)?.Name);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("piano")]
    public void Returns_nothing_when_unsure(string spoken) => Assert.Null(HabitMatcher.Find(Habits, spoken));

    [Fact]
    public void Returns_nothing_for_no_words() => Assert.Null(HabitMatcher.Find(Habits, null));
}
