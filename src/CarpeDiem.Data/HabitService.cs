using CarpeDiem.Core.Abstractions;
using CarpeDiem.Core.Models;
using CarpeDiem.Core.Scheduling;

namespace CarpeDiem.Data;

public sealed class HabitService : IHabitService
{
    private readonly DataStore _store;
    private readonly IClock _clock;

    public HabitService(DataStore store, IClock clock)
    {
        _store = store;
        _clock = clock;

        // Self-heal cached streaks on startup (cheap: one pass over each habit's check-ins).
        _store.Read(s =>
        {
            foreach (var habit in s.Habits.Values)
            {
                Recalculate(s, habit);
            }

            return 0;
        });
    }

    public IReadOnlyList<Habit> GetHabits(bool includeArchived = false) => _store.Read(s =>
        s.Habits.Values
            .Where(h => includeArchived || !h.IsArchived)
            .OrderBy(h => h.IsArchived)
            .ThenBy(h => h.Order)
            .ThenBy(h => h.CreatedAt)
            .Select(h => h.Clone())
            .ToList());

    public Habit? Get(Guid id) => _store.Read(s => s.Habits.TryGetValue(id, out var h) ? h.Clone() : null);

    public Habit Create(Habit habit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(habit.Name);
        return _store.Write(s =>
        {
            var stored = Sanitize(habit.Clone());
            if (s.Habits.ContainsKey(stored.Id))
            {
                stored.Id = Guid.NewGuid();
            }

            stored.Order = s.Habits.Count == 0 ? 0 : s.Habits.Values.Max(h => h.Order) + 1;
            stored.CreatedAt = DateTime.UtcNow;
            if (stored.StartDate == default)
            {
                stored.StartDate = _clock.Today;
            }

            stored.Stats = new HabitStats();
            s.Habits[stored.Id] = stored;
            return stored.Clone();
        });
    }

    public void Update(Habit habit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(habit.Name);
        _store.Write(s =>
        {
            var existing = Find(s, habit.Id);
            var updated = Sanitize(habit.Clone());
            updated.CreatedAt = existing.CreatedAt;
            updated.Order = existing.Order;
            s.Habits[updated.Id] = updated;
            Recalculate(s, updated); // the schedule may have changed
        });
    }

    public void Delete(Guid id) => _store.Write(s =>
    {
        s.Habits.Remove(id);
        s.Entries.Remove(id);
    });

    public void SetArchived(Guid id, bool archived) => _store.Write(s => Find(s, id).IsArchived = archived);

    public void Reorder(IReadOnlyList<Guid> orderedIds) => _store.Write(s =>
    {
        for (var i = 0; i < orderedIds.Count; i++)
        {
            if (s.Habits.TryGetValue(orderedIds[i], out var habit))
            {
                habit.Order = i;
            }
        }
    });

    public int GetCount(Guid habitId, DateOnly date) => _store.Read(s =>
        s.Entries.TryGetValue(habitId, out var days) ? days.GetValueOrDefault(date) : 0);

    public IReadOnlyDictionary<DateOnly, int> GetEntries(Guid habitId, DateOnly from, DateOnly to) => _store.Read(s =>
    {
        var result = new Dictionary<DateOnly, int>();
        if (!s.Entries.TryGetValue(habitId, out var days))
        {
            return result;
        }

        // For short ranges probe each day (O(range · log n)); otherwise scan the sorted entries once.
        if (to.DayNumber - from.DayNumber < days.Count)
        {
            for (var d = from; d <= to; d = d.AddDays(1))
            {
                if (days.TryGetValue(d, out var count))
                {
                    result[d] = count;
                }
            }
        }
        else
        {
            foreach (var (date, count) in days)
            {
                if (date > to)
                {
                    break;
                }

                if (date >= from)
                {
                    result[date] = count;
                }
            }
        }

        return result;
    });

    public void AddCheckIns(Guid habitId, DateOnly date, int delta) =>
        _store.Write(s => SetCountCore(s, habitId, date, current => current + delta));

    public void SetCheckIns(Guid habitId, DateOnly date, int count) =>
        _store.Write(s => SetCountCore(s, habitId, date, _ => count));

    public StreakSummary GetSummary(Guid habitId, DateOnly today) => _store.Read(s =>
    {
        var habit = Find(s, habitId);
        var entries = s.Entries.TryGetValue(habitId, out var days) ? days : [];
        return StreakCalculator.Compute(habit.Schedule, entries, today);
    });

    public HabitStatus GetStatus(Habit habit, DateOnly today)
    {
        var schedule = habit.Schedule;
        var period = schedule.PeriodContaining(today);
        var done = GetEntries(habit.Id, period.Start, period.End).Values.Sum();
        var streak = StreakCalculator.EffectiveStreak(schedule, habit.Stats.CurrentStreak, habit.Stats.LastCompletedPeriod, today);
        return new HabitStatus(streak, done, schedule.TimesPerPeriod, schedule.IsScheduled(today), period);
    }

    private void SetCountCore(DataStore s, Guid habitId, DateOnly date, Func<int, int> change)
    {
        var habit = Find(s, habitId);
        if (!s.Entries.TryGetValue(habitId, out var days))
        {
            s.Entries[habitId] = days = [];
        }

        var next = Math.Clamp(change(days.GetValueOrDefault(date)), 0, 999);
        if (next == 0)
        {
            days.Remove(date);
        }
        else
        {
            days[date] = next;
        }

        Recalculate(s, habit);
    }

    private void Recalculate(DataStore s, Habit habit)
    {
        var entries = s.Entries.TryGetValue(habit.Id, out var days) ? days : [];
        habit.Stats = HabitStats.From(StreakCalculator.Compute(habit.Schedule, entries, _clock.Today));
    }

    private static Habit Find(DataStore s, Guid id) =>
        s.Habits.TryGetValue(id, out var habit) ? habit : throw new KeyNotFoundException($"Habit {id} not found.");

    private static Habit Sanitize(Habit habit)
    {
        habit.Name = habit.Name.Trim();
        habit.Description = string.IsNullOrWhiteSpace(habit.Description) ? null : habit.Description.Trim();
        habit.Icon = string.IsNullOrWhiteSpace(habit.Icon) ? "✨" : habit.Icon.Trim();
        habit.Recurrence = habit.Recurrence.Normalize() with { FromCompletion = false };
        habit.TimesPerPeriod = habit.Recurrence.HasSpecificDays ? 1 : Math.Clamp(habit.TimesPerPeriod, 1, 999);
        return habit;
    }
}
