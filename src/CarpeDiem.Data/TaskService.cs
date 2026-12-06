using CarpeDiem.Core.Abstractions;
using CarpeDiem.Core.Models;
using CarpeDiem.Core.Scheduling;

namespace CarpeDiem.Data;

public sealed class TaskService(DataStore store) : ITaskService
{
    private static readonly string[] ProjectPalette =
        ["#4f7cac", "#e2673a", "#3d9970", "#9b59b6", "#d4a017", "#c0392b", "#16a085", "#7f8c8d"];

    public TodoTask? Get(Guid id) => store.Read(s => s.Tasks.TryGetValue(id, out var t) ? t.Clone() : null);

    public IReadOnlyList<TodoTask> Query(TaskQuery query) => store.Read(s =>
    {
        IEnumerable<TodoTask> tasks = s.Tasks.Values;

        if (!query.IncludeSubtasks)
        {
            tasks = tasks.Where(t => t.ParentId is null);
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
            tasks = tasks.Where(t => t.ProjectId is null);
        }

        if (query.ProjectId is { } projectId)
        {
            tasks = tasks.Where(t => t.ProjectId == projectId);
        }

        if (!string.IsNullOrWhiteSpace(query.Label))
        {
            tasks = tasks.Where(t => t.Labels.Contains(query.Label, StringComparer.OrdinalIgnoreCase));
        }

        if (query.HasDueDate || query.DueFrom is not null || query.DueTo is not null)
        {
            tasks = tasks.Where(t => t.DueDate is not null);
        }

        if (query.DueFrom is { } from)
        {
            tasks = tasks.Where(t => t.DueDate >= from);
        }

        if (query.DueTo is { } to)
        {
            tasks = tasks.Where(t => t.DueDate <= to);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            tasks = tasks.Where(t =>
                t.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (t.Description?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                t.Labels.Any(l => l.Contains(term, StringComparison.OrdinalIgnoreCase)));
        }

        var sorted = query.OnlyCompleted
            ? tasks.OrderByDescending(t => t.CompletedAt)
            : tasks.OrderBy(t => t, TaskOrder.Instance);

        return sorted.Select(t => t.Clone()).ToList();
    });

    public IReadOnlyList<TodoTask> GetSubtasks(Guid parentId) => store.Read(s =>
        s.Tasks.Values
            .Where(t => t.ParentId == parentId)
            .OrderBy(t => t.IsCompleted)
            .ThenBy(t => t.Order)
            .ThenBy(t => t.CreatedAt)
            .Select(t => t.Clone())
            .ToList());

    public IReadOnlyDictionary<Guid, (int Done, int Total)> GetSubtaskProgress() => store.Read(s =>
    {
        var result = new Dictionary<Guid, (int Done, int Total)>();
        foreach (var task in s.Tasks.Values)
        {
            if (task.ParentId is { } parent)
            {
                var (done, total) = result.GetValueOrDefault(parent);
                result[parent] = (done + (task.IsCompleted ? 1 : 0), total + 1);
            }
        }

        return result;
    });

    public TodoTask Add(TodoTask task)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(task.Title);
        return store.Write(s =>
        {
            var stored = Sanitize(s, task.Clone());
            if (s.Tasks.ContainsKey(stored.Id))
            {
                stored.Id = Guid.NewGuid();
            }

            stored.CreatedAt = DateTime.UtcNow;
            stored.Order = s.Tasks.Count == 0 ? 0 : s.Tasks.Values.Max(t => t.Order) + 1;
            stored.IsCompleted = false;
            stored.CompletedAt = null;
            s.Tasks[stored.Id] = stored;
            return stored.Clone();
        });
    }

    public void Update(TodoTask task)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(task.Title);
        store.Write(s =>
        {
            var existing = Find(s, task.Id);
            var updated = Sanitize(s, task.Clone());
            updated.CreatedAt = existing.CreatedAt;

            // Sub-tasks follow their parent's project.
            if (updated.ProjectId != existing.ProjectId)
            {
                foreach (var child in s.Tasks.Values.Where(t => t.ParentId == updated.Id))
                {
                    child.ProjectId = updated.ProjectId;
                }
            }

            s.Tasks[updated.Id] = updated;
        });
    }

    public void Delete(Guid id) => store.Write(s =>
    {
        var toRemove = new Stack<Guid>();
        toRemove.Push(id);
        while (toRemove.TryPop(out var current))
        {
            s.Tasks.Remove(current);
            foreach (var child in s.Tasks.Values.Where(t => t.ParentId == current).Select(t => t.Id).ToList())
            {
                toRemove.Push(child);
            }
        }
    });

    public DateOnly? Complete(Guid id, DateTime now, DateOnly today) => store.Write(s =>
    {
        var task = Find(s, id);
        if (task.IsCompleted)
        {
            return (DateOnly?)null;
        }

        s.Completions.Add(new TaskCompletion(task.Id, task.Title, task.ProjectId, now));

        if (task.Recurrence is { } rule && task.ParentId is null)
        {
            var next = rule.NextAfter(rule.FromCompletion ? today : task.DueDate ?? today);
            while (next <= today)
            {
                next = rule.NextAfter(next); // catch up overdue repeats instead of piling them up
            }

            task.DueDate = next;

            // A new round of a recurring task starts with fresh sub-tasks.
            foreach (var child in s.Tasks.Values.Where(t => t.ParentId == task.Id))
            {
                child.IsCompleted = false;
                child.CompletedAt = null;
            }

            return next;
        }

        task.IsCompleted = true;
        task.CompletedAt = now;
        foreach (var child in s.Tasks.Values.Where(t => t.ParentId == task.Id && !t.IsCompleted))
        {
            child.IsCompleted = true;
            child.CompletedAt = now;
        }

        return null;
    });

    public void Reopen(Guid id) => store.Write(s =>
    {
        var task = Find(s, id);
        task.IsCompleted = false;
        task.CompletedAt = null;

        var last = s.Completions.FindLastIndex(c => c.TaskId == id);
        if (last >= 0)
        {
            s.Completions.RemoveAt(last);
        }
    });

    public IReadOnlyList<TaskCompletion> GetCompletions(DateTime since) => store.Read(s =>
    {
        // Completions are appended in time order, so binary-search the start instead of scanning everything.
        var list = s.Completions;
        int lo = 0, hi = list.Count;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (list[mid].CompletedAt < since)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return list.GetRange(lo, list.Count - lo);
    });

    public IReadOnlyList<string> GetLabels() => store.Read(s =>
        s.Tasks.Values
            .Where(t => !t.IsCompleted)
            .SelectMany(t => t.Labels)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList());

    public IReadOnlyDictionary<Guid, int> CountOpenByProject(out int inbox)
    {
        var (counts, inboxCount) = store.Read(s =>
        {
            var result = new Dictionary<Guid, int>();
            var none = 0;
            foreach (var task in s.Tasks.Values)
            {
                if (task.IsCompleted || task.ParentId is not null)
                {
                    continue;
                }

                if (task.ProjectId is { } projectId)
                {
                    result[projectId] = result.GetValueOrDefault(projectId) + 1;
                }
                else
                {
                    none++;
                }
            }

            return (result, none);
        });

        inbox = inboxCount;
        return counts;
    }

    public int CountDueBy(DateOnly date) => store.Read(s =>
        s.Tasks.Values.Count(t => !t.IsCompleted && t.ParentId is null && t.DueDate <= date));

    public IReadOnlyList<Project> GetProjects() => store.Read(s =>
        s.Projects.Values.Where(p => !p.IsArchived).OrderBy(p => p.Order).Select(p => p.Clone()).ToList());

    public Project? GetProject(Guid id) => store.Read(s => s.Projects.TryGetValue(id, out var p) ? p.Clone() : null);

    public Project? FindProject(string name) => store.Read(s =>
        s.Projects.Values.FirstOrDefault(p => p.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase))?.Clone());

    public Project AddProject(string name, string? color = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return store.Write(s =>
        {
            var project = new Project
            {
                Name = name.Trim(),
                Color = color ?? ProjectPalette[s.Projects.Count % ProjectPalette.Length],
                Order = s.Projects.Count == 0 ? 0 : s.Projects.Values.Max(p => p.Order) + 1,
            };
            s.Projects[project.Id] = project;
            return project.Clone();
        });
    }

    public void UpdateProject(Project project)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(project.Name);
        store.Write(s =>
        {
            if (!s.Projects.ContainsKey(project.Id))
            {
                throw new KeyNotFoundException($"Project {project.Id} not found.");
            }

            var copy = project.Clone();
            copy.Name = copy.Name.Trim();
            s.Projects[copy.Id] = copy;
        });
    }

    public void DeleteProject(Guid id) => store.Write(s =>
    {
        s.Projects.Remove(id);
        foreach (var task in s.Tasks.Values.Where(t => t.ProjectId == id))
        {
            task.ProjectId = null;
        }
    });

    private static TodoTask Find(DataStore s, Guid id) =>
        s.Tasks.TryGetValue(id, out var task) ? task : throw new KeyNotFoundException($"Task {id} not found.");

    private static TodoTask Sanitize(DataStore s, TodoTask task)
    {
        task.Title = task.Title.Trim();
        task.Description = string.IsNullOrWhiteSpace(task.Description) ? null : task.Description.Trim();
        task.Labels = task.Labels
            .Select(l => l.Trim().TrimStart('@'))
            .Where(l => l.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (task.ProjectId is { } projectId && !s.Projects.ContainsKey(projectId))
        {
            task.ProjectId = null;
        }

        if (task.ParentId is { } parentId)
        {
            if (parentId == task.Id || !s.Tasks.TryGetValue(parentId, out var parent))
            {
                task.ParentId = null;
            }
            else
            {
                task.ProjectId = parent.ProjectId;
            }
        }

        if (task.DueDate is null)
        {
            task.DueTime = null;
        }

        if (task.Recurrence is { } rule)
        {
            rule = rule.Normalize();
            if (rule is { Frequency: Frequency.Monthly, DayOfMonth: 0 } && task.DueDate is { } due)
            {
                rule = rule with { DayOfMonth = due.Day };
            }

            task.Recurrence = rule;
        }

        return task;
    }

    /// <summary>Due date, then time, then priority, then manual order. Undated tasks go last.</summary>
    private sealed class TaskOrder : IComparer<TodoTask>
    {
        public static readonly TaskOrder Instance = new();

        public int Compare(TodoTask? x, TodoTask? y)
        {
            if (ReferenceEquals(x, y))
            {
                return 0;
            }

            if (x is null)
            {
                return 1;
            }

            if (y is null)
            {
                return -1;
            }

            var c = (x.DueDate ?? DateOnly.MaxValue).CompareTo(y.DueDate ?? DateOnly.MaxValue);
            if (c != 0)
            {
                return c;
            }

            c = (x.DueTime ?? TimeOnly.MaxValue).CompareTo(y.DueTime ?? TimeOnly.MaxValue);
            if (c != 0)
            {
                return c;
            }

            c = x.Priority.CompareTo(y.Priority);
            if (c != 0)
            {
                return c;
            }

            c = x.Order.CompareTo(y.Order);
            return c != 0 ? c : x.CreatedAt.CompareTo(y.CreatedAt);
        }
    }
}
