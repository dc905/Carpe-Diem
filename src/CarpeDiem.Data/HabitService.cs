using CarpeDiem.Core.Abstractions;
using CarpeDiem.Core.Models;
using CarpeDiem.Core.Rules;
using CarpeDiem.Core.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace CarpeDiem.Data;

/// <summary>Habits for the signed-in user, stored with EF Core. Every query is filtered by user.</summary>
public sealed class HabitService(
    IDbContextFactory<AppDbContext> dbFactory,
    ICurrentUser user,
    IClock clock,
    ChangeHub changes) : IHabitService
{
    // Quick double-taps run concurrently in Blazor; serialize this session's writes.
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    private string UserId => user.UserId;

    public async Task<IReadOnlyList<Habit>> GetHabitsAsync(bool includeArchived = false)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await Mine(db)
            .Where(h => includeArchived || !h.IsArchived)
            .OrderBy(h => h.IsArchived).ThenBy(h => h.Order).ThenBy(h => h.CreatedAt)
            .AsNoTracking()
            .ToListAsync();
    }

    public async Task<Habit?> GetAsync(Guid id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await Mine(db).AsNoTracking().FirstOrDefaultAsync(h => h.Id == id);
    }

    public async Task<IReadOnlyList<HabitOverview>> GetOverviewAsync(DateOnly today, bool includeArchived = false)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var habits = await Mine(db)
            .Where(h => includeArchived || !h.IsArchived)
            .OrderBy(h => h.IsArchived).ThenBy(h => h.Order).ThenBy(h => h.CreatedAt)
            .AsNoTracking()
            .ToListAsync();

        if (habits.Count == 0)
        {
            return [];
        }

        // One query for every habit's current period and the last 7 days, instead of one per habit.
        var from = habits.Min(h => HabitRules.WindowStart(h, today));
        var userId = UserId;
        var entries = await db.HabitEntries
            .Where(e => e.UserId == userId && e.Date >= from && e.Date <= today)
            .AsNoTracking()
            .ToListAsync();

        var byHabit = entries
            .Where(e => e.Count > 0)
            .GroupBy(e => e.HabitId)
            .ToDictionary(g => g.Key, g => (IReadOnlyDictionary<DateOnly, int>)g.ToDictionary(e => e.Date, e => e.Count));
        var skipsByHabit = entries
            .Where(e => e.Skipped)
            .GroupBy(e => e.HabitId)
            .ToDictionary(g => g.Key, g => (IReadOnlySet<DateOnly>)g.Select(e => e.Date).ToHashSet());
        var weekStart = today.AddDays(-6);
        IReadOnlyDictionary<DateOnly, int> none = new Dictionary<DateOnly, int>();
        IReadOnlySet<DateOnly> noSkips = new HashSet<DateOnly>();

        return habits.Select(habit =>
        {
            var mine = byHabit.GetValueOrDefault(habit.Id) ?? none;
            var skips = skipsByHabit.GetValueOrDefault(habit.Id) ?? noSkips;
            var recent = mine.Where(e => e.Key >= weekStart).ToDictionary(e => e.Key, e => e.Value);
            return new HabitOverview(habit, HabitRules.Status(habit, mine, today, skips), recent, skips);
        }).ToList();
    }

    public async Task<Habit> CreateAsync(Habit habit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(habit.Name);
        await using var db = await dbFactory.CreateDbContextAsync();

        var stored = HabitRules.Sanitize(habit.Clone());
        stored.Id = Guid.NewGuid();
        stored.UserId = UserId;
        stored.CreatedAt = DateTime.UtcNow;
        stored.Order = (await Mine(db).MaxAsync(h => (int?)h.Order) ?? -1) + 1;
        if (stored.StartDate == default)
        {
            stored.StartDate = clock.Today;
        }

        stored.ApplyStats(StreakCalculator.Compute(stored.Schedule, [], clock.Today));
        db.Habits.Add(stored);
        await db.SaveChangesAsync();
        changes.Publish(stored.UserId);
        return stored;
    }

    public async Task UpdateAsync(Habit habit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(habit.Name);
        await WriteAsync(async db =>
        {
            var existing = await Find(db, habit.Id);
            var clean = HabitRules.Sanitize(habit.Clone());
            existing.Name = clean.Name;
            existing.Description = clean.Description;
            existing.Icon = clean.Icon;
            existing.Color = clean.Color;
            existing.Recurrence = clean.Recurrence;
            existing.TimesPerPeriod = clean.TimesPerPeriod;
            existing.StartDate = clean.StartDate == default ? existing.StartDate : clean.StartDate;
            existing.IsArchived = clean.IsArchived;
            existing.ReminderTime = clean.ReminderTime;
            existing.AutoCheckIn = clean.AutoCheckIn;
            existing.Group = clean.Group;
            existing.EndDate = clean.EndDate;
            existing.Unit = clean.Unit;
            existing.Step = clean.Step;

            // The schedule may have changed, so recount from history.
            var entries = await db.HabitEntries.Where(e => e.HabitId == existing.Id).AsNoTracking().ToListAsync();
            existing.ApplyStats(Compute(existing, entries, clock.Today));
        });
    }

    public Task DeleteAsync(Guid id) => WriteAsync(async db =>
    {
        var userId = UserId;
        await db.HabitEntries.Where(e => e.HabitId == id && e.UserId == userId).ExecuteDeleteAsync();
        await Mine(db).Where(h => h.Id == id).ExecuteDeleteAsync();
    });

    public Task SetArchivedAsync(Guid id, bool archived) => WriteAsync(async db =>
        await Mine(db).Where(h => h.Id == id).ExecuteUpdateAsync(s => s.SetProperty(h => h.IsArchived, archived)));

    public async Task<IReadOnlyDictionary<DateOnly, int>> GetEntriesAsync(Guid habitId, DateOnly from, DateOnly to)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var userId = UserId;
        return await db.HabitEntries
            .Where(e => e.HabitId == habitId && e.UserId == userId && e.Date >= from && e.Date <= to && e.Count > 0)
            .AsNoTracking()
            .ToDictionaryAsync(e => e.Date, e => e.Count);
    }

    public async Task<IReadOnlySet<DateOnly>> GetSkipsAsync(Guid habitId, DateOnly from, DateOnly to)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var userId = UserId;
        var dates = await db.HabitEntries
            .Where(e => e.HabitId == habitId && e.UserId == userId && e.Date >= from && e.Date <= to && e.Skipped)
            .Select(e => e.Date)
            .ToListAsync();
        return dates.ToHashSet();
    }

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyDictionary<DateOnly, int>>> GetAllEntriesAsync(DateOnly from, DateOnly to)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var userId = UserId;
        var entries = await db.HabitEntries
            .Where(e => e.UserId == userId && e.Date >= from && e.Date <= to && e.Count > 0)
            .AsNoTracking()
            .ToListAsync();
        return entries
            .GroupBy(e => e.HabitId)
            .ToDictionary(g => g.Key, g => (IReadOnlyDictionary<DateOnly, int>)g.ToDictionary(e => e.Date, e => e.Count));
    }

    public Task SetSkippedAsync(Guid habitId, DateOnly date, bool skipped) => WriteAsync(async db =>
    {
        var habit = await Find(db, habitId);
        var entries = await db.HabitEntries.Where(e => e.HabitId == habitId).ToListAsync();
        var entry = entries.FirstOrDefault(e => e.Date == date);

        if (skipped && entry is null)
        {
            entry = new HabitEntry { HabitId = habitId, UserId = habit.UserId, Date = date, Skipped = true };
            db.HabitEntries.Add(entry);
            entries.Add(entry);
        }
        else if (entry is not null)
        {
            entry.Skipped = skipped;
            if (!skipped && entry.Count == 0)
            {
                db.HabitEntries.Remove(entry);
                entries.Remove(entry);
            }
        }

        habit.ApplyStats(Compute(habit, entries, clock.Today));
    });

    public Task ReorderAsync(IReadOnlyList<Guid> orderedIds) => WriteAsync(async db =>
    {
        var habits = await Mine(db).ToListAsync();
        var position = orderedIds.Select((id, index) => (id, index)).ToDictionary(x => x.id, x => x.index);
        foreach (var habit in habits)
        {
            habit.Order = position.TryGetValue(habit.Id, out var index) ? index : orderedIds.Count + habit.Order;
        }
    });

    public Task AddCheckInsAsync(Guid habitId, DateOnly date, int delta) => SetCountAsync(habitId, date, current => current + delta);

    public Task SetCheckInsAsync(Guid habitId, DateOnly date, int count) => SetCountAsync(habitId, date, _ => count);

    public Task SetCheckInsAsync(Guid habitId, IReadOnlyDictionary<DateOnly, int> counts) => WriteAsync(async db =>
    {
        var habit = await Find(db, habitId);
        var entries = await db.HabitEntries.Where(e => e.HabitId == habitId).ToListAsync();
        var byDate = entries.ToDictionary(e => e.Date);

        foreach (var (date, value) in counts)
        {
            var count = Math.Clamp(value, 0, HabitRules.MaxCheckInsPerDay);
            if (byDate.TryGetValue(date, out var entry))
            {
                if (count == 0 && !entry.Skipped)
                {
                    db.HabitEntries.Remove(entry);
                    entries.Remove(entry);
                }
                else
                {
                    entry.Count = count;
                    entry.Skipped &= count == 0;
                }
            }
            else if (count > 0)
            {
                ExtendStart(habit, date);
                entry = new HabitEntry { HabitId = habitId, UserId = habit.UserId, Date = date, Count = count };
                db.HabitEntries.Add(entry);
                entries.Add(entry);
            }
        }

        habit.ApplyStats(Compute(habit, entries, clock.Today));
    });

    public async Task<StreakSummary> GetSummaryAsync(Guid habitId, DateOnly today)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var habit = await Mine(db).AsNoTracking().FirstOrDefaultAsync(h => h.Id == habitId)
            ?? throw new KeyNotFoundException($"Habit {habitId} not found.");
        var entries = await db.HabitEntries.Where(e => e.HabitId == habitId).AsNoTracking().ToListAsync();
        return Compute(habit, entries, today);
    }

    private Task SetCountAsync(Guid habitId, DateOnly date, Func<int, int> change) => WriteAsync(async db =>
    {
        var habit = await Find(db, habitId);

        // Load this habit's history once: it's needed for the new streak anyway.
        var entries = await db.HabitEntries.Where(e => e.HabitId == habitId).ToListAsync();
        var entry = entries.FirstOrDefault(e => e.Date == date);
        var next = Math.Clamp(change(entry?.Count ?? 0), 0, HabitRules.MaxCheckInsPerDay);

        if (next > 0)
        {
            ExtendStart(habit, date);
        }

        if (entry is null && next > 0)
        {
            entry = new HabitEntry { HabitId = habitId, UserId = habit.UserId, Date = date, Count = next };
            db.HabitEntries.Add(entry);
            entries.Add(entry);
        }
        else if (entry is not null && next == 0 && !entry.Skipped)
        {
            db.HabitEntries.Remove(entry);
            entries.Remove(entry);
        }
        else if (entry is not null)
        {
            entry.Count = next;
            entry.Skipped &= next == 0; // checking in on a skipped day un-skips it
        }

        habit.ApplyStats(Compute(habit, entries, clock.Today));
    });

    /// <summary>
    /// Filling in a day before the habit started (e.g. a streak you already had elsewhere) moves the start back,
    /// so those days count. Never into the future.
    /// </summary>
    private void ExtendStart(Habit habit, DateOnly date)
    {
        if (date < habit.StartDate && date <= clock.Today)
        {
            habit.StartDate = date;
        }
    }

    private IQueryable<Habit> Mine(AppDbContext db)
    {
        var userId = UserId;
        return db.Habits.Where(h => h.UserId == userId);
    }

    private async Task<Habit> Find(AppDbContext db, Guid id) =>
        await Mine(db).FirstOrDefaultAsync(h => h.Id == id) ?? throw new KeyNotFoundException($"Habit {id} not found.");

    private static StreakSummary Compute(Habit habit, IReadOnlyCollection<HabitEntry> entries, DateOnly today) =>
        StreakCalculator.Compute(
            habit.Schedule,
            entries.Where(e => e.Count > 0).Select(e => new KeyValuePair<DateOnly, int>(e.Date, e.Count)),
            today,
            entries.Where(e => e.Skipped).Select(e => e.Date));

    private async Task WriteAsync(Func<AppDbContext, Task> write)
    {
        await _writeLock.WaitAsync();
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync();
            await write(db);
            await db.SaveChangesAsync();
        }
        finally
        {
            _writeLock.Release();
        }

        changes.Publish(UserId);
    }
}
