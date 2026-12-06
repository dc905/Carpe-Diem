using CarpeDiem.Core.Models;

namespace CarpeDiem.Core.Abstractions;

public interface ITaskService
{
    TodoTask? Get(Guid id);

    /// <summary>Returns matching tasks sorted by due date, time, priority and manual order.</summary>
    IReadOnlyList<TodoTask> Query(TaskQuery query);

    IReadOnlyList<TodoTask> GetSubtasks(Guid parentId);

    /// <summary>Completed / total sub-task counts for every task that has sub-tasks, computed in one pass.</summary>
    IReadOnlyDictionary<Guid, (int Done, int Total)> GetSubtaskProgress();

    TodoTask Add(TodoTask task);

    void Update(TodoTask task);

    /// <summary>Deletes a task and its sub-tasks.</summary>
    void Delete(Guid id);

    /// <summary>
    /// Completes a task. Recurring tasks move to their next date and stay open;
    /// the returned value is that next date, or <c>null</c> when the task was closed.
    /// </summary>
    DateOnly? Complete(Guid id, DateTime now, DateOnly today);

    void Reopen(Guid id);

    IReadOnlyList<TaskCompletion> GetCompletions(DateTime since);

    IReadOnlyList<string> GetLabels();

    /// <summary>Open, top-level task counts per project (<c>null</c> key = Inbox).</summary>
    IReadOnlyDictionary<Guid, int> CountOpenByProject(out int inbox);

    int CountDueBy(DateOnly date);

    IReadOnlyList<Project> GetProjects();

    Project? GetProject(Guid id);

    Project? FindProject(string name);

    Project AddProject(string name, string? color = null);

    void UpdateProject(Project project);

    /// <summary>Deletes a project; its tasks move to the Inbox.</summary>
    void DeleteProject(Guid id);
}

/// <summary>Filters for <see cref="ITaskService.Query"/>. All conditions are combined with AND.</summary>
public sealed record TaskQuery
{
    /// <summary>Only tasks without a project.</summary>
    public bool InboxOnly { get; init; }

    public Guid? ProjectId { get; init; }

    public string? Label { get; init; }

    public DateOnly? DueFrom { get; init; }

    public DateOnly? DueTo { get; init; }

    /// <summary>Only tasks that have a due date.</summary>
    public bool HasDueDate { get; init; }

    public bool IncludeCompleted { get; init; }

    public bool OnlyCompleted { get; init; }

    /// <summary>Include sub-tasks in the result (they are hidden from lists by default).</summary>
    public bool IncludeSubtasks { get; init; }

    public string? Search { get; init; }
}
