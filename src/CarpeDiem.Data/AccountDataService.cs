using System.Text.Json;
using System.Text.Json.Serialization;
using CarpeDiem.Core.Abstractions;
using CarpeDiem.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace CarpeDiem.Data;

/// <summary>Backup, restore and wipe for the signed-in user's data.</summary>
public sealed class AccountDataService(
    IDbContextFactory<AppDbContext> dbFactory,
    ICurrentUser user,
    ChangeHub changes) : IAccountDataService
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public async Task<byte[]> ExportAsync()
    {
        var userId = user.UserId;
        await using var db = await dbFactory.CreateDbContextAsync();
        var backup = new Backup
        {
            Habits = await db.Habits.Where(h => h.UserId == userId).OrderBy(h => h.Order).AsNoTracking().ToListAsync(),
            Entries = await db.HabitEntries.Where(e => e.UserId == userId).OrderBy(e => e.Date).AsNoTracking().ToListAsync(),
            Projects = await db.Projects.Where(p => p.UserId == userId).OrderBy(p => p.Order).AsNoTracking().ToListAsync(),
            Tasks = await db.Tasks.Where(t => t.UserId == userId).OrderBy(t => t.CreatedAt).AsNoTracking().ToListAsync(),
            Completions = await db.TaskCompletions.Where(c => c.UserId == userId).OrderBy(c => c.CompletedAt).AsNoTracking().ToListAsync(),
            Journal = await db.DailyEntries.Where(e => e.UserId == userId).OrderBy(e => e.Date).AsNoTracking().ToListAsync(),
            FocusSessions = await db.FocusSessions.Where(f => f.UserId == userId).OrderBy(f => f.StartedAt).AsNoTracking().ToListAsync(),
        };
        return JsonSerializer.SerializeToUtf8Bytes(backup, JsonOptions);
    }

    public async Task ImportAsync(Stream json)
    {
        var backup = await JsonSerializer.DeserializeAsync<Backup>(json, JsonOptions)
            ?? throw new InvalidDataException("The file doesn't contain Carpe Diem data.");

        var userId = user.UserId;

        // Fresh ids: the same backup may be restored into several accounts.
        var ids = new Dictionary<Guid, Guid>();
        Guid Map(Guid old) => ids.TryGetValue(old, out var mapped) ? mapped : ids[old] = Guid.NewGuid();
        Guid? MapOptional(Guid? old) => old is { } value && ids.TryGetValue(value, out var mapped) ? mapped : null;

        foreach (var habit in backup.Habits)
        {
            habit.Id = Map(habit.Id);
            habit.UserId = userId;
        }

        foreach (var project in backup.Projects)
        {
            project.Id = Map(project.Id);
            project.UserId = userId;
        }

        foreach (var task in backup.Tasks)
        {
            task.Id = Map(task.Id);
        }

        foreach (var task in backup.Tasks)
        {
            task.UserId = userId;
            task.ProjectId = MapOptional(task.ProjectId);
            task.ParentId = MapOptional(task.ParentId);
            task.CreatedAt = DateTime.SpecifyKind(task.CreatedAt, DateTimeKind.Utc);
            task.CompletedAt = task.CompletedAt is { } done ? DateTime.SpecifyKind(done, DateTimeKind.Utc) : null;
        }

        var habitIds = backup.Habits.Select(h => h.Id).ToHashSet();
        var entries = backup.Entries
            .Where(e => ids.ContainsKey(e.HabitId) && (e.Count > 0 || e.Skipped))
            .Select(e => new HabitEntry { HabitId = ids[e.HabitId], UserId = userId, Date = e.Date, Count = Math.Max(0, e.Count), Skipped = e.Skipped })
            .Where(e => habitIds.Contains(e.HabitId))
            .GroupBy(e => (e.HabitId, e.Date))
            .Select(g => new HabitEntry
            {
                HabitId = g.Key.HabitId,
                UserId = userId,
                Date = g.Key.Date,
                Count = g.Sum(e => e.Count),
                Skipped = g.Any(e => e.Skipped) && g.Sum(e => e.Count) == 0,
            })
            .ToList();

        foreach (var completion in backup.Completions)
        {
            completion.Id = Guid.NewGuid();
            completion.UserId = userId;
            completion.TaskId = ids.TryGetValue(completion.TaskId, out var task) ? task : Guid.NewGuid();
            completion.ProjectId = MapOptional(completion.ProjectId);
            completion.CompletedAt = DateTime.SpecifyKind(completion.CompletedAt, DateTimeKind.Utc);
        }

        foreach (var habit in backup.Habits)
        {
            habit.CreatedAt = DateTime.SpecifyKind(habit.CreatedAt, DateTimeKind.Utc);
        }

        var journal = backup.Journal
            .GroupBy(e => e.Date)
            .Select(g => new DailyEntry { UserId = userId, Date = g.Key, Mood = g.Last().Mood, Note = g.Last().Note })
            .ToList();

        foreach (var session in backup.FocusSessions)
        {
            session.Id = Guid.NewGuid();
            session.UserId = userId;
            session.HabitId = MapOptional(session.HabitId);
            session.TaskId = MapOptional(session.TaskId);
            session.StartedAt = DateTime.SpecifyKind(session.StartedAt, DateTimeKind.Utc);
            session.EndedAt ??= session.StartedAt.AddMinutes(session.PlannedMinutes);
            session.EndedAt = DateTime.SpecifyKind(session.EndedAt.Value, DateTimeKind.Utc);
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        await DeleteAllCore(db, userId);

        // Parents before children so the self-reference is satisfied on insert.
        db.Habits.AddRange(backup.Habits);
        db.Projects.AddRange(backup.Projects);
        db.HabitEntries.AddRange(entries);
        db.TaskCompletions.AddRange(backup.Completions);
        db.DailyEntries.AddRange(journal);
        db.FocusSessions.AddRange(backup.FocusSessions);
        await db.SaveChangesAsync();

        foreach (var level in Levels(backup.Tasks))
        {
            db.Tasks.AddRange(level);
            await db.SaveChangesAsync();
        }

        await transaction.CommitAsync();
        changes.Publish(userId);
    }

    public async Task DeleteAllAsync()
    {
        var userId = user.UserId;
        await using var db = await dbFactory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        await DeleteAllCore(db, userId);
        await transaction.CommitAsync();
        changes.Publish(userId);
    }

    public async Task<bool> IsEmptyAsync()
    {
        var userId = user.UserId;
        await using var db = await dbFactory.CreateDbContextAsync();
        return !await db.Habits.AnyAsync(h => h.UserId == userId) && !await db.Tasks.AnyAsync(t => t.UserId == userId);
    }

    private static async Task DeleteAllCore(AppDbContext db, string userId)
    {
        await db.HabitEntries.Where(e => e.UserId == userId).ExecuteDeleteAsync();
        await db.Habits.Where(h => h.UserId == userId).ExecuteDeleteAsync();
        await db.TaskCompletions.Where(c => c.UserId == userId).ExecuteDeleteAsync();
        await db.Tasks.Where(t => t.UserId == userId).ExecuteDeleteAsync();
        await db.Projects.Where(p => p.UserId == userId).ExecuteDeleteAsync();
        await db.DailyEntries.Where(e => e.UserId == userId).ExecuteDeleteAsync();
        await db.FocusSessions.Where(f => f.UserId == userId).ExecuteDeleteAsync();
        await db.WeeklyReviews.Where(r => r.UserId == userId).ExecuteDeleteAsync();
    }

    /// <summary>Splits tasks into levels (top-level first, then their children, …).</summary>
    private static IEnumerable<List<TodoTask>> Levels(List<TodoTask> tasks)
    {
        var placed = new HashSet<Guid>();
        var remaining = tasks.ToList();
        while (remaining.Count > 0)
        {
            var level = remaining.Where(t => t.ParentId is null || placed.Contains(t.ParentId.Value)).ToList();
            if (level.Count == 0)
            {
                // Orphans (parent missing from the file) become top-level tasks.
                remaining.ForEach(t => t.ParentId = null);
                level = remaining.ToList();
            }

            foreach (var task in level)
            {
                placed.Add(task.Id);
                remaining.Remove(task);
            }

            yield return level;
        }
    }

    private sealed class Backup
    {
        public int Version { get; set; } = 3;

        public List<Habit> Habits { get; set; } = [];

        public List<HabitEntry> Entries { get; set; } = [];

        public List<Project> Projects { get; set; } = [];

        public List<TodoTask> Tasks { get; set; } = [];

        public List<TaskCompletion> Completions { get; set; } = [];

        public List<DailyEntry> Journal { get; set; } = [];

        public List<FocusSession> FocusSessions { get; set; } = [];
    }
}
