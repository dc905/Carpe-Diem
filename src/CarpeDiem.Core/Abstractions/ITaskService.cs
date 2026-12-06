using CarpeDiem.Core.Models;

namespace CarpeDiem.Core.Abstractions;

/// <summary>The signed-in user's tasks and projects. Implementations only ever see that user's data.</summary>
public interface ITaskService
{
    Task<TodoTask?> GetAsync(Guid id);

    /// <summary>Returns matching tasks sorted by due date, time, priority and manual order.</summary>
    Task<IReadOnlyList<TodoTask>> QueryAsync(TaskQuery query);

    Task<IReadOnlyList<TodoTask>> GetSubtasksAsync(Guid parentId);

    /// <summary>Completed / total sub-task counts for every task that has sub-tasks.</summary>
    Task<IReadOnlyDictionary<Guid, (int Done, int Total)>> GetSubtaskProgressAsync();

    Task<TodoTask> AddAsync(TodoTask task);

    Task UpdateAsync(TodoTask task);

    /// <summary>Moves several tasks to a new date in one save.</summary>
    Task RescheduleAsync(IReadOnlyCollection<Guid> ids, DateOnly date);

    /// <summary>Deletes a task and its sub-tasks.</summary>
    Task DeleteAsync(Guid id);

    /// <summary>
    /// Completes a task. Recurring tasks move to their next date and stay open;
    /// the returned value is that next date, or <c>null</c> when the task was closed.
    /// </summary>
    Task<DateOnly?> CompleteAsync(Guid id);

    Task ReopenAsync(Guid id);

    /// <summary>Completions since a moment in time (UTC), oldest first.</summary>
    Task<IReadOnlyList<TaskCompletion>> GetCompletionsAsync(DateTime sinceUtc);

    Task<IReadOnlyList<string>> GetLabelsAsync();

    /// <summary>Badge counts for navigation.</summary>
    Task<TaskCounts> GetCountsAsync(DateOnly today);

    Task<IReadOnlyList<Project>> GetProjectsAsync();

    Task<Project?> GetProjectAsync(Guid id);

    Task<Project?> FindProjectAsync(string name);

    Task<Project> AddProjectAsync(string name, string? color = null);

    Task UpdateProjectAsync(Project project);

    /// <summary>Deletes a project; its tasks move to the Inbox.</summary>
    Task DeleteProjectAsync(Guid id);
}

/// <param name="Inbox">Open top-level tasks without a project.</param>
/// <param name="DueByToday">Open top-level tasks due today or overdue.</param>
/// <param name="ByProject">Open top-level tasks per project.</param>
public sealed record TaskCounts(int Inbox, int DueByToday, IReadOnlyDictionary<Guid, int> ByProject);

/// <summary>Filters for <see cref="ITaskService.QueryAsync"/>. All conditions are combined with AND.</summary>
public sealed record TaskQuery
{
    /// <summary>Only tasks without a project.</summary>
    public bool InboxOnly { get; init; }

    public Guid? ProjectId { get; init; }

    public string? Label { get; init; }

    public DateOnly? DueFrom { get; init; }

    public DateOnly? DueTo { get; init; }

    public bool IncludeCompleted { get; init; }

    public bool OnlyCompleted { get; init; }

    /// <summary>Include sub-tasks in the result (they are hidden from lists by default).</summary>
    public bool IncludeSubtasks { get; init; }

    public string? Search { get; init; }
}
