namespace CarpeDiem.Core.Models;

/// <summary>One line about the day plus a mood from 1 (rough) to 5 (great).</summary>
public sealed class DailyEntry
{
    public string UserId { get; set; } = string.Empty;

    public DateOnly Date { get; set; }

    /// <summary>1–5, or null if not picked.</summary>
    public int? Mood { get; set; }

    public string? Note { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public static readonly string[] MoodEmoji = ["😞", "😕", "😐", "🙂", "😄"];

    public static readonly string[] MoodNames = ["Rough", "Meh", "Okay", "Good", "Great"];
}

/// <summary>A timed block of focused work, optionally counting as a habit check-in when finished.</summary>
public sealed class FocusSession
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string UserId { get; set; } = string.Empty;

    public string Label { get; set; } = "Focus";

    public DateTime StartedAt { get; set; }

    public int PlannedMinutes { get; set; }

    public DateTime? EndedAt { get; set; }

    /// <summary>True when the timer ran to the end (rather than being stopped early).</summary>
    public bool Completed { get; set; }

    public Guid? HabitId { get; set; }

    public Guid? TaskId { get; set; }

    public DateTime PlannedEnd => StartedAt.AddMinutes(PlannedMinutes);

    public bool IsActive(DateTime utcNow) => EndedAt is null && utcNow < PlannedEnd;

    /// <summary>Minutes actually focused.</summary>
    public double Minutes(DateTime utcNow) =>
        Math.Max(0, ((EndedAt ?? (utcNow < PlannedEnd ? utcNow : PlannedEnd)) - StartedAt).TotalMinutes);
}

/// <summary>Per-user settings for the optional features.</summary>
public sealed class UserPreferences
{
    public string UserId { get; set; } = string.Empty;

    // Focus ----------------------------------------------------------------

    /// <summary>iPhone Shortcut to run when a focus session starts (e.g. one that turns on a Focus mode).</summary>
    public string? FocusStartShortcut { get; set; }

    /// <summary>iPhone Shortcut to run when a focus session ends.</summary>
    public string? FocusEndShortcut { get; set; }

    // Site blocking (browser extension) --------------------------------------

    /// <summary>Sites the browser extension blocks, e.g. youtube.com.</summary>
    public List<string> BlockedSites { get; set; } = ["youtube.com", "instagram.com", "tiktok.com", "reddit.com", "x.com"];

    /// <summary>Habits that must be done today before blocked sites unlock. Empty = only block during focus sessions.</summary>
    public List<Guid> UnlockHabitIds { get; set; } = [];

    // Calendar --------------------------------------------------------------

    /// <summary>Secret token for the private calendar feed of your tasks.</summary>
    public string? CalendarFeedToken { get; set; }

    /// <summary>Legacy single calendar link. Moved into <see cref="Calendars"/> on first read.</summary>
    public string? ExternalCalendarUrl { get; set; }

    /// <summary>External calendars (iCal links) shown alongside your tasks, e.g. classes, shifts and Moodle deadlines.</summary>
    public List<CalendarLink> Calendars { get; set; } = [];

    // Sharing ---------------------------------------------------------------

    /// <summary>Secret token for the public accountability page. Null = sharing off.</summary>
    public string? ShareToken { get; set; }

    public List<Guid> SharedHabitIds { get; set; } = [];

    // Reminders -------------------------------------------------------------

    /// <summary>Minutes before a timed task's due time to notify (0 = at the time).</summary>
    public int TaskReminderLeadMinutes { get; set; } = 10;

    /// <summary>A morning summary of what's due, or null for none.</summary>
    public TimeOnly? MorningBriefTime { get; set; } = new(8, 0);

    /// <summary>An evening nudge to rate the day and finish habits, or null for none.</summary>
    public TimeOnly? EveningCheckInTime { get; set; } = new(21, 0);

    public UserPreferences Clone()
    {
        var copy = (UserPreferences)MemberwiseClone();
        copy.BlockedSites = [.. BlockedSites];
        copy.UnlockHabitIds = [.. UnlockHabitIds];
        copy.SharedHabitIds = [.. SharedHabitIds];
        copy.Calendars = [.. Calendars];
        return copy;
    }
}

/// <summary>A personal access token for the browser extension or scripts. Only a hash is stored.</summary>
public sealed class ApiToken
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string UserId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>First characters, shown so you can tell tokens apart.</summary>
    public string Prefix { get; set; } = string.Empty;

    public string TokenHash { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? LastUsedAt { get; set; }
}

/// <summary>A browser or phone that agreed to receive push notifications.</summary>
public sealed class PushSubscription
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string UserId { get; set; } = string.Empty;

    public string Endpoint { get; set; } = string.Empty;

    /// <summary>The browser's public key (base64url).</summary>
    public string P256dh { get; set; } = string.Empty;

    /// <summary>The browser's auth secret (base64url).</summary>
    public string Auth { get; set; } = string.Empty;

    public string? Device { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>A cached weekly review, so the AI is called at most once per week unless asked again.</summary>
public sealed class WeeklyReview
{
    public string UserId { get; set; } = string.Empty;

    public DateOnly WeekStart { get; set; }

    public string Text { get; set; } = string.Empty;

    public DateTime GeneratedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>An external calendar subscription: a display name, its iCal link and the colour of its events.</summary>
public sealed record CalendarLink(string Name, string Url, string Color)
{
    public const int MaxCount = 8;

    public static readonly string[] Palette = ["#2563eb", "#16a34a", "#d97706", "#db2777", "#7c3aed", "#0891b2", "#dc2626", "#4b5563"];
}

/// <summary>Someone whose shared streaks you follow, added with their share link.</summary>
public sealed class Friend
{
    public const int MaxCount = 30;

    public Guid Id { get; set; } = Guid.NewGuid();

    public string UserId { get; set; } = string.Empty;

    /// <summary>The token from their share link. If they make a new link or stop sharing, it stops working.</summary>
    public string ShareToken { get; set; } = string.Empty;

    /// <summary>What you call them; defaults to their display name.</summary>
    public string? Nickname { get; set; }

    public DateTime AddedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>A private key for a connected service (e.g. Hevy), stored encrypted. Never shown again after saving.</summary>
public sealed class IntegrationKey
{
    public string UserId { get; set; } = string.Empty;

    public string Provider { get; set; } = string.Empty;

    /// <summary>The key, encrypted with the app's data-protection keys.</summary>
    public string Secret { get; set; } = string.Empty;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
