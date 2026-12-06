using CarpeDiem.Core.Models;
using CarpeDiem.Core.Scheduling;

namespace CarpeDiem.Core.Abstractions;

/// <summary>The signed-in user's habits. Implementations only ever see that user's data.</summary>
public interface IHabitService
{
    Task<IReadOnlyList<Habit>> GetHabitsAsync(bool includeArchived = false);

    Task<Habit?> GetAsync(Guid id);

    /// <summary>Every habit with its status and the last 7 days of check-ins, loaded in one round trip.</summary>
    Task<IReadOnlyList<HabitOverview>> GetOverviewAsync(DateOnly today, bool includeArchived = false);

    Task<Habit> CreateAsync(Habit habit);

    Task UpdateAsync(Habit habit);

    Task DeleteAsync(Guid id);

    Task SetArchivedAsync(Guid id, bool archived);

    /// <summary>Check-ins between two dates (inclusive), keyed by date. Days without check-ins are omitted.</summary>
    Task<IReadOnlyDictionary<DateOnly, int>> GetEntriesAsync(Guid habitId, DateOnly from, DateOnly to);

    /// <summary>Adds <paramref name="delta"/> check-ins on a date (never going below zero) and refreshes the cached streak.</summary>
    Task AddCheckInsAsync(Guid habitId, DateOnly date, int delta);

    /// <summary>Sets the exact number of check-ins on a date and refreshes the cached streak.</summary>
    Task SetCheckInsAsync(Guid habitId, DateOnly date, int count);

    /// <summary>Sets many days' check-ins at once (e.g. importing history) with a single streak recount.</summary>
    Task SetCheckInsAsync(Guid habitId, IReadOnlyDictionary<DateOnly, int> counts);

    /// <summary>Full statistics, computed from history.</summary>
    Task<StreakSummary> GetSummaryAsync(Guid habitId, DateOnly today);
}

/// <param name="Streak">Current streak, adjusted for missed periods.</param>
/// <param name="Done">Check-ins in the current period.</param>
/// <param name="Target">Check-ins needed to complete the current period.</param>
/// <param name="IsDueToday">Whether today is a scheduled day for the habit.</param>
/// <param name="Period">The current period.</param>
public sealed record HabitStatus(int Streak, int Done, int Target, bool IsDueToday, DateRange Period)
{
    public bool IsComplete => Done >= Target;

    public double Progress => Target == 0 ? 0 : Math.Min(1, (double)Done / Target);
}

/// <summary>A habit as shown in lists: its status plus recent check-ins for the 7-day strip.</summary>
public sealed record HabitOverview(Habit Habit, HabitStatus Status, IReadOnlyDictionary<DateOnly, int> Recent)
{
    public int TodayCount(DateOnly today) => Recent.GetValueOrDefault(today);
}
