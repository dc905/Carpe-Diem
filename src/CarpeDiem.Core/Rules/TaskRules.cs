using CarpeDiem.Core.Models;
using CarpeDiem.Core.Scheduling;

namespace CarpeDiem.Core.Rules;

/// <summary>Storage-independent task logic, shared by every task service implementation.</summary>
public static class TaskRules
{
    public static readonly string[] ProjectPalette =
        ["#4f7cac", "#e2673a", "#3d9970", "#9b59b6", "#d4a017", "#c0392b", "#16a085", "#7f8c8d"];

    /// <summary>Trims text, de-duplicates labels and keeps dates and recurrence consistent.</summary>
    public static TodoTask Sanitize(TodoTask task)
    {
        task.Title = task.Title.Trim();
        task.Description = string.IsNullOrWhiteSpace(task.Description) ? null : task.Description.Trim();
        task.Labels = task.Labels
            .Select(l => l.Trim().TrimStart('@'))
            .Where(l => l.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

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

    /// <summary>
    /// The date a recurring task moves to when completed on <paramref name="today"/>, or <c>null</c>
    /// if the task doesn't repeat. Overdue repeats are caught up instead of piling up.
    /// </summary>
    public static DateOnly? NextDueDate(TodoTask task, DateOnly today)
    {
        if (task.Recurrence is not { } rule || task.ParentId is not null)
        {
            return null;
        }

        var next = rule.NextAfter(rule.FromCompletion ? today : task.DueDate ?? today);
        while (next <= today)
        {
            next = rule.NextAfter(next);
        }

        return next;
    }

    /// <summary>Due date, then time, then priority, then manual order. Undated tasks go last.</summary>
    public static IComparer<TodoTask> Order { get; } = Comparer<TodoTask>.Create((x, y) =>
    {
        var c = (x.DueDate ?? DateOnly.MaxValue).CompareTo(y.DueDate ?? DateOnly.MaxValue);
        if (c == 0)
        {
            c = (x.DueTime ?? TimeOnly.MaxValue).CompareTo(y.DueTime ?? TimeOnly.MaxValue);
        }

        if (c == 0)
        {
            c = x.Priority.CompareTo(y.Priority);
        }

        if (c == 0)
        {
            c = x.Order.CompareTo(y.Order);
        }

        return c != 0 ? c : x.CreatedAt.CompareTo(y.CreatedAt);
    });

    /// <summary>Whether a task matches a free-text search.</summary>
    public static bool Matches(TodoTask task, string term) =>
        task.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
        (task.Description?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
        task.Labels.Any(l => l.Contains(term, StringComparison.OrdinalIgnoreCase));
}
