namespace CarpeDiem.Web.Services;

/// <summary>Which task (if any) is open in the task editor. One editor lives in the layout and serves every page.</summary>
public sealed class TaskEditorState
{
    public Guid? TaskId { get; private set; }

    public event Action? Changed;

    public void Open(Guid id)
    {
        TaskId = id;
        Changed?.Invoke();
    }

    public void Close()
    {
        TaskId = null;
        Changed?.Invoke();
    }
}

/// <summary>Which habit is open in the habit editor. <see cref="IsNew"/> opens a blank form.</summary>
public sealed class HabitEditorState
{
    public Guid? HabitId { get; private set; }

    public bool IsOpen { get; private set; }

    public bool IsNew => IsOpen && HabitId is null;

    public event Action? Changed;

    public void Open(Guid? id = null)
    {
        HabitId = id;
        IsOpen = true;
        Changed?.Invoke();
    }

    public void Close()
    {
        HabitId = null;
        IsOpen = false;
        Changed?.Invoke();
    }
}
