using CarpeDiem.Core.Abstractions;
using CarpeDiem.Core.Models;

namespace CarpeDiem.Web.Services;

/// <summary>
/// Per-session cache of projects and sub-task counts used by every task list on a page.
/// A page like Upcoming shows many lists; they share one load, which is dropped as soon as data changes.
/// </summary>
public sealed class TaskLookups : IDisposable
{
    private readonly ITaskService _tasks;
    private readonly IChangeNotifier _notifier;
    private Task<Snapshot>? _snapshot;

    public TaskLookups(ITaskService tasks, IChangeNotifier notifier)
    {
        _tasks = tasks;
        _notifier = notifier;
        _notifier.Changed += Invalidate;
    }

    public sealed record Snapshot(
        IReadOnlyDictionary<Guid, Project> Projects,
        IReadOnlyDictionary<Guid, (int Done, int Total)> Subtasks);

    public Task<Snapshot> GetAsync() => _snapshot ??= LoadAsync();

    private async Task<Snapshot> LoadAsync()
    {
        try
        {
            var projects = (await _tasks.GetProjectsAsync()).ToDictionary(p => p.Id);
            var subtasks = await _tasks.GetSubtaskProgressAsync();
            return new Snapshot(projects, subtasks);
        }
        catch
        {
            _snapshot = null; // don't cache failures
            throw;
        }
    }

    private void Invalidate() => _snapshot = null;

    public void Dispose() => _notifier.Changed -= Invalidate;
}
