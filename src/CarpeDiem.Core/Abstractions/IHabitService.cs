using CarpeDiem.Core.Models;
using CarpeDiem.Core.Scheduling;

namespace CarpeDiem.Core.Abstractions;

public interface IHabitService
{
    IReadOnlyList<Habit> GetHabits(bool includeArchived = false);

    Habit? Get(Guid id);

    Habit Create(Habit habit);

    void Update(Habit habit);

    void Delete(Guid id);

    void SetArchived(Guid id, bool archived);

    void Reorder(IReadOnlyList<Guid> orderedIds);

    /// <summary>Check-ins logged on <paramref name="date"/>.</summary>
    int GetCount(Guid habitId, DateOnly date);

    /// <summary>Check-ins between two dates (inclusive), keyed by date. Days without check-ins are omitted.</summary>
    IReadOnlyDictionary<DateOnly, int> GetEntries(Guid habitId, DateOnly from, DateOnly to);

    /// <summary>Adds <paramref name="delta"/> check-ins on a date (never going below zero) and refreshes the cached streak.</summary>
    void AddCheckIns(Guid habitId, DateOnly date, int delta);

    /// <summary>Sets the exact number of check-ins on a date and refreshes the cached streak.</summary>
    void SetCheckIns(Guid habitId, DateOnly date, int count);

    /// <summary>Full statistics, computed from history.</summary>
    StreakSummary GetSummary(Guid habitId, DateOnly today);

    /// <summary>Lightweight status for list views: uses the cached streak and only the current period's check-ins.</summary>
    HabitStatus GetStatus(Habit habit, DateOnly today);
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
