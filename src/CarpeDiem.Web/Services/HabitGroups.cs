using CarpeDiem.Core.Abstractions;

namespace CarpeDiem.Web.Services;

public static class HabitGroups
{
    /// <summary>
    /// Splits habits into their groups, keeping each list's order: ungrouped habits first (no heading),
    /// then each group in the order its first habit appears.
    /// </summary>
    public static IReadOnlyList<(string? Name, IReadOnlyList<HabitOverview> Habits)> Split(IEnumerable<HabitOverview> habits)
    {
        var list = habits.ToList();
        var groups = list.GroupBy(h => h.Habit.Group?.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => (Name: string.IsNullOrEmpty(g.Key) ? null : g.First().Habit.Group!.Trim(), Habits: (IReadOnlyList<HabitOverview>)g.ToList()))
            .OrderBy(g => g.Name is null ? -1 : list.IndexOf(g.Habits[0]))
            .ToList();
        return groups;
    }
}
