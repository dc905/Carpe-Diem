using CarpeDiem.Core.Models;

namespace CarpeDiem.Core.Abstractions;

/// <summary>A mood and a note for each day.</summary>
public interface IJournalService
{
    Task<DailyEntry?> GetAsync(DateOnly date);

    Task<IReadOnlyList<DailyEntry>> GetRangeAsync(DateOnly from, DateOnly to);

    /// <summary>Saves (or clears, when both are empty) the entry for a day.</summary>
    Task SaveAsync(DateOnly date, int? mood, string? note);
}

/// <summary>Timed focus sessions.</summary>
public interface IFocusService
{
    /// <summary>The running session, if any. Sessions whose time ran out are finished (and their habit checked in) here.</summary>
    Task<FocusSession?> GetActiveAsync();

    /// <summary>Starts a session, ending any running one first.</summary>
    Task<FocusSession> StartAsync(string label, int minutes, Guid? habitId = null, Guid? taskId = null);

    /// <summary>Ends the running session. A completed session with a linked habit checks that habit in.</summary>
    Task<FocusSession?> FinishAsync(bool completed);

    Task<IReadOnlyList<FocusSession>> GetSinceAsync(DateTime sinceUtc);
}

/// <summary>The signed-in user's settings for optional features.</summary>
public interface IPreferencesService
{
    Task<UserPreferences> GetAsync();

    Task SaveAsync(UserPreferences preferences);

    /// <summary>Creates (or replaces) the secret calendar-feed token and returns it.</summary>
    Task<string> ResetCalendarTokenAsync();

    /// <summary>Turns the public share page on (returning its token) or off (returning null).</summary>
    Task<string?> SetSharingAsync(bool enabled);
}

/// <summary>Personal access tokens for the browser extension.</summary>
public interface IApiTokenService
{
    /// <summary>Creates a token. The plain value is returned once and never stored.</summary>
    Task<(ApiToken Token, string Secret)> CreateAsync(string name);

    Task<IReadOnlyList<ApiToken>> ListAsync();

    Task RevokeAsync(Guid id);
}

/// <summary>This user's push-notification subscriptions.</summary>
public interface IPushSubscriptionService
{
    Task SaveAsync(string endpoint, string p256dh, string auth, string? device);

    Task RemoveAsync(string endpoint);

    Task<IReadOnlyList<PushSubscription>> ListAsync();
}

/// <summary>Cached AI weekly reviews.</summary>
public interface IWeeklyReviewStore
{
    Task<WeeklyReview?> GetAsync(DateOnly weekStart);

    Task SaveAsync(DateOnly weekStart, string text);
}

/// <summary>The people this user follows.</summary>
public interface IFriendService
{
    Task<IReadOnlyList<Friend>> ListAsync();

    /// <summary>Adds a friend from a share link or token. Returns null if it's already there or the limit is reached.</summary>
    Task<Friend?> AddAsync(string shareToken, string? nickname);

    Task RenameAsync(Guid id, string? nickname);

    Task RemoveAsync(Guid id);
}

/// <summary>This user's encrypted keys for connected services. The encryption itself happens in the web layer.</summary>
public interface IIntegrationKeyService
{
    Task<bool> HasAsync(string provider);

    Task SetAsync(string provider, string protectedSecret);

    Task RemoveAsync(string provider);
}
