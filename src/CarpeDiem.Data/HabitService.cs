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
            .GroupBy(e => e.HabitId)
            .ToDictionary(g => g.Key, g => (IReadOnlyDictionary<DateOnly, int>)g.ToDictionary(e => e.Date, e => e.Count));
        var weekStart = today.AddDays(-6);
        IReadOnlyDictionary<DateOnly, int> none = new Dictionary<DateOnly, int>();

        return habits.Select(habit =>
        {
            var mine = byHabit.GetValueOrDefault(habit.Id) ?? none;
            var recent = mine.Where(e => e.Key >= weekStart).ToDictionary(e => e.Key, e => e.Value);
            return new HabitOverview(habit, HabitRules.Status(habit, mine, today), recent);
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

            // The schedule may have changed, so recount from history.
            var entries = await db.HabitEntries.Where(e => e.HabitId == existing.Id).AsNoTracking().ToListAsync();
            existing.ApplyStats(StreakCalculator.Compute(existing.Schedule, AsPairs(entries), clock.Today));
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
            .Where(e => e.HabitId == habitId && e.UserId == userId && e.Date >= from && e.Date <= to)
            .AsNoTracking()
            .ToDictionaryAsync(e => e.Date, e => e.Count);
    }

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
                if (count == 0)
                {
                    db.HabitEntries.Remove(entry);
                    entries.Remove(entry);
                }
                else
                {
                    entry.Count = count;
                }
            }
            else if (count > 0)
            {
                entry = new HabitEntry { HabitId = habitId, UserId = habit.UserId, Date = date, Count = count };
                db.HabitEntries.Add(entry);
                entries.Add(entry);
            }
        }

        habit.ApplyStats(StreakCalculator.Compute(habit.Schedule, AsPairs(entries), clock.Today));
    });

    public async Task<StreakSummary> GetSummaryAsync(Guid habitId, DateOnly today)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var habit = await Mine(db).AsNoTracking().FirstOrDefaultAsync(h => h.Id == habitId)
            ?? throw new KeyNotFoundException($"Habit {habitId} not found.");
        var entries = await db.HabitEntries.Where(e => e.HabitId == habitId).AsNoTracking().ToListAsync();
        return StreakCalculator.Compute(habit.Schedule, AsPairs(entries), today);
    }

    private Task SetCountAsync(Guid habitId, DateOnly date, Func<int, int> change) => WriteAsync(async db =>
    {
        var habit = await Find(db, habitId);

        // Load this habit's history once: it's needed for the new streak anyway.
        var entries = await db.HabitEntries.Where(e => e.HabitId == habitId).ToListAsync();
        var entry = entries.FirstOrDefault(e => e.Date == date);
        var next = Math.Clamp(change(entry?.Count ?? 0), 0, HabitRules.MaxCheckInsPerDay);

        if (entry is null && next > 0)
        {
            entry = new HabitEntry { HabitId = habitId, UserId = habit.UserId, Date = date, Count = next };
            db.HabitEntries.Add(entry);
            entries.Add(entry);
        }
        else if (entry is not null && next == 0)
        {
            db.HabitEntries.Remove(entry);
            entries.Remove(entry);
        }
        else if (entry is not null)
        {
            entry.Count = next;
        }

        habit.ApplyStats(StreakCalculator.Compute(habit.Schedule, AsPairs(entries), clock.Today));
    });

    private IQueryable<Habit> Mine(AppDbContext db)
    {
        var userId = UserId;
        return db.Habits.Where(h => h.UserId == userId);
    }

    private async Task<Habit> Find(AppDbContext db, Guid id) =>
        await Mine(db).FirstOrDefaultAsync(h => h.Id == id) ?? throw new KeyNotFoundException($"Habit {id} not found.");

    private static IEnumerable<KeyValuePair<DateOnly, int>> AsPairs(IEnumerable<HabitEntry> entries) =>
        entries.Select(e => new KeyValuePair<DateOnly, int>(e.Date, e.Count));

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
