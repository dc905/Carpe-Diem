using CarpeDiem.Core.Scheduling;

namespace CarpeDiem.Core.Models;

public sealed class TodoTask
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Owner of the task.</summary>
    public string UserId { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>The project the task belongs to; <c>null</c> means the Inbox.</summary>
    public Guid? ProjectId { get; set; }

    /// <summary>Parent task for sub-tasks.</summary>
    public Guid? ParentId { get; set; }

    public Priority Priority { get; set; } = Priority.P4;

    public DateOnly? DueDate { get; set; }

    public TimeOnly? DueTime { get; set; }

    /// <summary>When set, completing the task moves it to its next date instead of closing it.</summary>
    public Recurrence? Recurrence { get; set; }

    public List<string> Labels { get; set; } = [];

    public bool IsCompleted { get; set; }

    /// <summary>When the task was closed (UTC).</summary>
    public DateTime? CompletedAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public int Order { get; set; }

    public bool IsOverdue(DateOnly today) => !IsCompleted && DueDate < today;

    public TodoTask Clone()
    {
        var copy = (TodoTask)MemberwiseClone();
        copy.Labels = [.. Labels];
        return copy;
    }
}

/// <summary>A record of a task being checked off, kept so recurring tasks still show up in history and stats.</summary>
public sealed class TaskCompletion
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string UserId { get; set; } = string.Empty;

    public Guid TaskId { get; set; }

    public string Title { get; set; } = string.Empty;

    public Guid? ProjectId { get; set; }

    /// <summary>When it was completed (UTC).</summary>
    public DateTime CompletedAt { get; set; }
}
