namespace CarpeDiem.Core.Abstractions;

/// <summary>Raised after the signed-in user's data changes, so open views can refresh.</summary>
public interface IChangeNotifier
{
    event Action? Changed;
}

/// <summary>
/// Process-wide change feed. Services publish the id of the user whose data changed, and each open
/// session listens only for its own user, so a check-in on your phone refreshes your laptop too.
/// </summary>
public sealed class ChangeHub
{
    public event Action<string>? Changed;

    public void Publish(string userId) => Changed?.Invoke(userId);
}

/// <summary>Per-session view of <see cref="ChangeHub"/> filtered to the current user.</summary>
public sealed class UserChangeNotifier : IChangeNotifier, IDisposable
{
    private readonly ChangeHub _hub;
    private readonly ICurrentUser _user;

    public UserChangeNotifier(ChangeHub hub, ICurrentUser user)
    {
        _hub = hub;
        _user = user;
        _hub.Changed += OnChanged;
    }

    public event Action? Changed;

    private void OnChanged(string userId)
    {
        string? mine;
        try
        {
            mine = _user.UserId;
        }
        catch (InvalidOperationException)
        {
            return; // signed out
        }

        if (userId == mine)
        {
            Changed?.Invoke();
        }
    }

    public void Dispose() => _hub.Changed -= OnChanged;
}
