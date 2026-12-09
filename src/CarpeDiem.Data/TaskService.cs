using CarpeDiem.Core.Abstractions;
using CarpeDiem.Core.Models;
using CarpeDiem.Core.Rules;
using Microsoft.EntityFrameworkCore;

namespace CarpeDiem.Data;

/// <summary>Tasks and projects for the signed-in user, stored with EF Core. Every query is filtered by user.</summary>
public sealed class TaskService(
    IDbContextFactory<AppDbContext> dbFactory,
    ICurrentUser user,
    IClock clock,
    ChangeHub changes) : ITaskService
{
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    private string UserId => user.UserId;

    public async Task<TodoTask?> GetAsync(Guid id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await MyTasks(db).AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
    }

    public async Task<IReadOnlyList<TodoTask>> QueryAsync(TaskQuery query)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var tasks = MyTasks(db).AsNoTracking();

        if (!query.IncludeSubtasks)
        {
            tasks = tasks.Where(t => t.ParentId == null);
        }

        if (query.OnlyCompleted)
        {
            tasks = tasks.Where(t => t.IsCompleted);
        }
        else if (!query.IncludeCompleted)
        {
            tasks = tasks.Where(t => !t.IsCompleted);
        }

        if (query.InboxOnly)
        {
            tasks = tasks.Where(t => t.ProjectId == null);
        }

        if (query.ProjectId is { } projectId)
        {
            tasks = tasks.Where(t => t.ProjectId == projectId);
        }

        if (query.DueFrom is { } from)
        {
            tasks = tasks.Where(t => t.DueDate != null && t.DueDate >= from);
        }

        if (query.DueTo is { } to)
        {
            tasks = tasks.Where(t => t.DueDate != null && t.DueDate <= to);
        }

        if (query.OnlyCompleted)
        {
            tasks = tasks.OrderByDescending(t => t.CompletedAt).Take(500);
        }

        IEnumerable<TodoTask> result = await tasks.ToListAsync();

        // Labels are stored in one column and search should behave the same on every database,
        // so these two filters run in memory on the already-narrowed list.
        if (!string.IsNullOrWhiteSpace(query.Label))
        {
            result = result.Where(t => t.Labels.Contains(query.Label, StringComparer.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            result = result.Where(t => TaskRules.Matches(t, term));
        }

        return query.OnlyCompleted ? result.ToList() : result.Order(TaskRules.Order).ToList();
    }

    public async Task<IReadOnlyList<TodoTask>> GetSubtasksAsync(Guid parentId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await MyTasks(db)
            .Where(t => t.ParentId == parentId)
            .OrderBy(t => t.IsCompleted).ThenBy(t => t.Order).ThenBy(t => t.CreatedAt)
            .AsNoTracking()
            .ToListAsync();
    }

    public async Task<IReadOnlyDictionary<Guid, (int Done, int Total)>> GetSubtaskProgressAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var rows = await MyTasks(db)
            .Where(t => t.ParentId != null)
            .GroupBy(t => t.ParentId!.Value)
            .Select(g => new { Parent = g.Key, Done = g.Count(t => t.IsCompleted), Total = g.Count() })
            .ToListAsync();
        return rows.ToDictionary(r => r.Parent, r => (r.Done, r.Total));
    }

    public async Task<TodoTask> AddAsync(TodoTask task)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(task.Title);
        TodoTask stored = null!;
        await WriteAsync(async db =>
        {
            stored = TaskRules.Sanitize(task.Clone());
            stored.Id = Guid.NewGuid();
            stored.UserId = UserId;
            stored.CreatedAt = DateTime.UtcNow;
            stored.IsCompleted = false;
            stored.CompletedAt = null;
            stored.Order = (await MyTasks(db).MaxAsync(t => (int?)t.Order) ?? -1) + 1;

            if (stored.ParentId is { } parentId)
            {
                var parent = await MyTasks(db).AsNoTracking().FirstOrDefaultAsync(t => t.Id == parentId);
                stored.ParentId = parent?.Id;
                stored.ProjectId = parent?.ProjectId ?? stored.ProjectId;
            }

            stored.ProjectId = await OwnProjectOrNull(db, stored.ProjectId);
            if (stored.Recurrence is not null && stored.DueDate is null)
            {
                stored.DueDate = stored.Recurrence.FirstOnOrAfter(clock.Today);
            }

            db.Tasks.Add(stored);
        });
        return stored;
    }

    public Task UpdateAsync(TodoTask task)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(task.Title);
        return WriteAsync(async db =>
        {
            var existing = await Find(db, task.Id);
            var clean = TaskRules.Sanitize(task.Clone());

            existing.Title = clean.Title;
            existing.Description = clean.Description;
            existing.Priority = clean.Priority;
            existing.DueDate = clean.DueDate;
            existing.DueTime = clean.DueTime;
            existing.Recurrence = clean.Recurrence;
            existing.Labels = clean.Labels;
            if (existing.Recurrence is not null && existing.DueDate is null)
            {
                existing.DueDate = existing.Recurrence.FirstOnOrAfter(clock.Today);
            }

            // Sub-tasks always live in their parent's project.
            if (existing.ParentId is null)
            {
                var projectId = await OwnProjectOrNull(db, clean.ProjectId);
                if (projectId != existing.ProjectId)
                {
                    existing.ProjectId = projectId;
                    await MyTasks(db).Where(t => t.ParentId == existing.Id)
                        .ExecuteUpdateAsync(s => s.SetProperty(t => t.ProjectId, projectId));
                }
            }
        });
    }

    public Task RescheduleAsync(IReadOnlyCollection<Guid> ids, DateOnly date) => WriteAsync(async db =>
        await MyTasks(db).Where(t => ids.Contains(t.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.DueDate, date)));

    public Task DeleteAsync(Guid id) => WriteAsync(async db =>
    {
        // Collect the task and all of its descendants, then delete them in one statement.
        var links = await MyTasks(db).Where(t => t.ParentId != null)
            .Select(t => new { t.Id, Parent = t.ParentId!.Value })
            .ToListAsync();
        var children = links.ToLookup(l => l.Parent, l => l.Id);

        var doomed = new List<Guid>();
        var stack = new Stack<Guid>();
        stack.Push(id);
        while (stack.TryPop(out var current))
        {
            doomed.Add(current);
            foreach (var child in children[current])
            {
                stack.Push(child);
            }
        }

        await MyTasks(db).Where(t => doomed.Contains(t.Id)).ExecuteDeleteAsync();
    });

    public async Task<DateOnly?> CompleteAsync(Guid id)
    {
        DateOnly? next = null;
        await WriteAsync(async db =>
        {
            var task = await Find(db, id);
            if (task.IsCompleted)
            {
                return;
            }

            var now = clock.UtcNow;
            db.TaskCompletions.Add(new TaskCompletion
            {
                UserId = task.UserId,
                TaskId = task.Id,
                Title = task.Title,
                ProjectId = task.ProjectId,
                CompletedAt = now,
            });

            next = TaskRules.NextDueDate(task, clock.Today);
            if (next is not null)
            {
                // Recurring: move to the next date and start the next round with fresh sub-tasks.
                task.DueDate = next;
                await MyTasks(db).Where(t => t.ParentId == id)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.IsCompleted, false).SetProperty(t => t.CompletedAt, (DateTime?)null));
                return;
            }

            task.IsCompleted = true;
            task.CompletedAt = now;
            await MyTasks(db).Where(t => t.ParentId == id && !t.IsCompleted)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.IsCompleted, true).SetProperty(t => t.CompletedAt, now));
        });
        return next;
    }

    public Task ReopenAsync(Guid id) => WriteAsync(async db =>
    {
        var task = await Find(db, id);
        task.IsCompleted = false;
        task.CompletedAt = null;

        var userId = UserId;
        var last = await db.TaskCompletions
            .Where(c => c.UserId == userId && c.TaskId == id)
            .OrderByDescending(c => c.CompletedAt)
            .FirstOrDefaultAsync();
        if (last is not null)
        {
            db.TaskCompletions.Remove(last);
        }
    });

    public async Task<IReadOnlyList<TaskCompletion>> GetCompletionsAsync(DateTime sinceUtc)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var userId = UserId;
        var since = DateTime.SpecifyKind(sinceUtc, DateTimeKind.Utc);
        return await db.TaskCompletions
            .Where(c => c.UserId == userId && c.CompletedAt >= since)
            .OrderBy(c => c.CompletedAt)
            .AsNoTracking()
            .ToListAsync();
    }

    public async Task<IReadOnlyList<string>> GetLabelsAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var lists = await MyTasks(db).Where(t => !t.IsCompleted).Select(t => t.Labels).ToListAsync();
        return lists.SelectMany(l => l)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<TaskCounts> GetCountsAsync(DateOnly today)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var open = await MyTasks(db)
            .Where(t => !t.IsCompleted && t.ParentId == null)
            .Select(t => new { t.ProjectId, t.DueDate })
            .ToListAsync();

        var byProject = open.Where(t => t.ProjectId != null)
            .GroupBy(t => t.ProjectId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());
        return new TaskCounts(open.Count(t => t.ProjectId == null), open.Count(t => t.DueDate <= today), byProject);
    }

    public async Task<IReadOnlyList<Project>> GetProjectsAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await MyProjects(db).Where(p => !p.IsArchived).OrderBy(p => p.Order).AsNoTracking().ToListAsync();
    }

    public async Task<Project?> GetProjectAsync(Guid id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await MyProjects(db).AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
    }

    public async Task<Project?> FindProjectAsync(string name)
    {
        var wanted = name.Trim().ToLower();
        await using var db = await dbFactory.CreateDbContextAsync();
        return await MyProjects(db).AsNoTracking().FirstOrDefaultAsync(p => p.Name.ToLower() == wanted);
    }

    public async Task<Project> AddProjectAsync(string name, string? color = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Project project = null!;
        await WriteAsync(async db =>
        {
            var count = await MyProjects(db).CountAsync();
            project = new Project
            {
                UserId = UserId,
                Name = HabitRules.Fit(name.Trim(), TaskRules.MaxProjectName),
                Color = color ?? TaskRules.ProjectPalette[count % TaskRules.ProjectPalette.Length],
                Order = (await MyProjects(db).MaxAsync(p => (int?)p.Order) ?? -1) + 1,
            };
            db.Projects.Add(project);
        });
        return project;
    }

    public Task UpdateProjectAsync(Project project)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(project.Name);
        return WriteAsync(async db =>
        {
            var existing = await MyProjects(db).FirstOrDefaultAsync(p => p.Id == project.Id)
                ?? throw new KeyNotFoundException($"Project {project.Id} not found.");
            existing.Name = HabitRules.Fit(project.Name.Trim(), TaskRules.MaxProjectName);
            existing.Color = project.Color;
            existing.IsArchived = project.IsArchived;
        });
    }

    public Task DeleteProjectAsync(Guid id) => WriteAsync(async db =>
    {
        await MyTasks(db).Where(t => t.ProjectId == id).ExecuteUpdateAsync(s => s.SetProperty(t => t.ProjectId, (Guid?)null));
        await MyProjects(db).Where(p => p.Id == id).ExecuteDeleteAsync();
    });

    private IQueryable<TodoTask> MyTasks(AppDbContext db)
    {
        var userId = UserId;
        return db.Tasks.Where(t => t.UserId == userId);
    }

    private IQueryable<Project> MyProjects(AppDbContext db)
    {
        var userId = UserId;
        return db.Projects.Where(p => p.UserId == userId);
    }

    private async Task<TodoTask> Find(AppDbContext db, Guid id) =>
        await MyTasks(db).FirstOrDefaultAsync(t => t.Id == id) ?? throw new KeyNotFoundException($"Task {id} not found.");

    /// <summary>Guards against attaching a task to someone else's project.</summary>
    private async Task<Guid?> OwnProjectOrNull(AppDbContext db, Guid? projectId) =>
        projectId is { } id && await MyProjects(db).AnyAsync(p => p.Id == id) ? id : null;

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
