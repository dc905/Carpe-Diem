using System.Text.Json;
using System.Text.RegularExpressions;

namespace CarpeDiem.Core.Rules;

/// <summary>
/// Automatic check-ins from other services. A habit's <c>AutoCheckIn</c> is stored as <c>provider:username</c>,
/// and the habit is checked in on each day the service shows activity (see <see cref="Providers"/>).
/// </summary>
public static partial class AutoCheckIn
{
    public const string GitHub = "github";
    public const string ChessCom = "chesscom";
    public const string LeetCode = "leetcode";
    public const string Hevy = "hevy";

    /// <summary>What's stored after the colon for services connected with a key instead of a username.</summary>
    public const string KeyAccount = "account";

    /// <param name="Key">Stored before the colon.</param>
    /// <param name="Available">False for integrations that are planned but not built yet.</param>
    /// <param name="NeedsKey">Connected with a private API key (kept encrypted, per account) rather than a public username.</param>
    public sealed record Provider(string Key, string Name, string Activity, string Placeholder, bool Available, bool NeedsKey = false, string? KeyHelp = null);

    public static readonly Provider[] Providers =
    [
        new(GitHub, "GitHub", "a push to a public repository", "GitHub username", true),
        new(ChessCom, "Chess.com", "a finished game", "Chess.com username", true),
        new(LeetCode, "LeetCode", "an accepted or attempted submission (beta)", "LeetCode username", true),
        new(Hevy, "Hevy", "a logged workout", "Hevy API key", true, NeedsKey: true,
            KeyHelp: "Needs Hevy Pro. Create a key at hevy.com → Settings → Developer."),
        new("strava", "Strava", "a recorded activity", string.Empty, false),
        new("health", "Apple Health", "steps, workouts and sleep", string.Empty, false),
        new("duolingo", "Duolingo", "a lesson", string.Empty, false),
    ];

    public static Provider? ProviderOf(string? autoCheckIn) =>
        autoCheckIn?.Split(':', 2) is [var key, _] ? Providers.FirstOrDefault(p => p.Available && p.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) : null;

    /// <summary>The username part of a stored auto check-in.</summary>
    public static string? UserOf(string? autoCheckIn) => autoCheckIn?.Split(':', 2) is [_, var user] ? user : null;

    [GeneratedRegex("^[A-Za-z0-9_-]{2,40}$")]
    private static partial Regex GenericUserPattern();

    [GeneratedRegex("^[A-Za-z0-9](?:[A-Za-z0-9]|-(?=[A-Za-z0-9])){0,38}$")]
    private static partial Regex GitHubUserPattern();

    /// <summary>Cleans user input like "https://github.com/dc905" or "@dc905" into "github:dc905". Invalid → null.</summary>
    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var parts = value.Trim().Split(':', 2);
        var provider = parts.Length == 2 ? Providers.FirstOrDefault(p => p.Available && p.Key.Equals(parts[0], StringComparison.OrdinalIgnoreCase)) : null;
        if (provider is null)
        {
            return null;
        }

        var user = provider.Key switch
        {
            Hevy => KeyAccount,
            GitHub => GitHubUser(parts[1]),
            ChessCom => SiteUser(parts[1], "chess.com/member/")?.ToLowerInvariant(),
            _ => SiteUser(parts[1], "leetcode.com/u/") ?? SiteUser(parts[1], "leetcode.com/"),
        };
        return user is null ? null : $"{provider.Key}:{user}";
    }

    private static string? SiteUser(string input, string marker)
    {
        var user = input.Trim().TrimStart('@');
        var at = user.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (at >= 0)
        {
            user = user[(at + marker.Length)..].Split('/', '?', '#')[0];
        }

        return GenericUserPattern().IsMatch(user) ? user : null;
    }

    public static string? GitHubUser(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }

        var user = input.Trim().TrimStart('@');
        var marker = user.IndexOf("github.com/", StringComparison.OrdinalIgnoreCase);
        if (marker >= 0)
        {
            user = user[(marker + "github.com/".Length)..].Split('/', '?', '#')[0];
        }

        return GitHubUserPattern().IsMatch(user) ? user : null;
    }

    /// <summary>Chess.com's monthly archive (<c>/pub/player/{user}/games/{yyyy}/{mm}</c>): local dates with a finished game.</summary>
    public static IReadOnlySet<DateOnly> ChessComActiveDays(string json, TimeZoneInfo zone)
    {
        var days = new HashSet<DateOnly>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("games", out var games) || games.ValueKind != JsonValueKind.Array)
        {
            return days;
        }

        foreach (var game in games.EnumerateArray())
        {
            if (game.TryGetProperty("end_time", out var end) && end.TryGetInt64(out var seconds))
            {
                days.Add(DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime, zone)));
            }
        }

        return days;
    }

    /// <summary>
    /// LeetCode's public submission calendar (<c>matchedUser.submissionCalendar</c>, a JSON object of
    /// UTC-midnight timestamps to counts). LeetCode's days are UTC days, so the dates are used as they are.
    /// </summary>
    public static IReadOnlySet<DateOnly> LeetCodeActiveDays(string json)
    {
        var days = new HashSet<DateOnly>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object ||
            !data.TryGetProperty("matchedUser", out var user) || user.ValueKind != JsonValueKind.Object ||
            !user.TryGetProperty("submissionCalendar", out var calendar) || calendar.ValueKind != JsonValueKind.String)
        {
            return days;
        }

        using var inner = JsonDocument.Parse(calendar.GetString() ?? "{}");
        foreach (var day in inner.RootElement.EnumerateObject())
        {
            if (long.TryParse(day.Name, out var seconds) && day.Value.TryGetInt32(out var count) && count > 0)
            {
                days.Add(DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime));
            }
        }

        return days;
    }

    /// <summary>Hevy's workout list (<c>/v1/workouts</c>): local dates with a workout, and the oldest start seen.</summary>
    public static (IReadOnlySet<DateOnly> Days, DateTime? Oldest, int PageCount) HevyWorkouts(string json, TimeZoneInfo zone)
    {
        var days = new HashSet<DateOnly>();
        DateTime? oldest = null;
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var pages = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("page_count", out var pc) && pc.TryGetInt32(out var n) ? n : 1;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("workouts", out var workouts) || workouts.ValueKind != JsonValueKind.Array)
        {
            return (days, null, pages);
        }

        foreach (var workout in workouts.EnumerateArray())
        {
            if (workout.TryGetProperty("start_time", out var start) && start.TryGetDateTime(out var at))
            {
                var utc = at.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(at, DateTimeKind.Utc) : at.ToUniversalTime();
                days.Add(DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, zone)));
                oldest = oldest is null || utc < oldest ? utc : oldest;
            }
        }

        return (days, oldest, pages);
    }

    /// <summary>The GitHub username of a habit's automatic check-in, if it has one.</summary>
    public static string? GitHubUserOf(string? autoCheckIn) =>
        autoCheckIn is not null && autoCheckIn.StartsWith(GitHub + ":", StringComparison.OrdinalIgnoreCase) ? autoCheckIn[(GitHub.Length + 1)..] : null;

    /// <summary>
    /// Reads GitHub's public events feed (<c>/users/{user}/events/public</c>) and returns the local dates with
    /// at least one push, created repository or merged pull request.
    /// </summary>
    public static IReadOnlySet<DateOnly> GitHubActiveDays(string json, TimeZoneInfo zone)
    {
        var days = new HashSet<DateOnly>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
        {
            return days;
        }

        foreach (var e in doc.RootElement.EnumerateArray())
        {
            var type = e.TryGetProperty("type", out var t) ? t.GetString() : null;
            var counts = type switch
            {
                "PushEvent" => true,
                "CreateEvent" => e.TryGetProperty("payload", out var p) && p.TryGetProperty("ref_type", out var r) && r.GetString() == "repository",
                "PullRequestEvent" => e.TryGetProperty("payload", out var p2) && p2.TryGetProperty("action", out var a) && a.GetString() == "closed"
                    && p2.TryGetProperty("pull_request", out var pr) && pr.TryGetProperty("merged", out var m) && m.ValueKind == JsonValueKind.True,
                _ => false,
            };

            if (counts && e.TryGetProperty("created_at", out var created) && created.TryGetDateTime(out var at))
            {
                days.Add(DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(at.ToUniversalTime(), DateTimeKind.Utc), zone)));
            }
        }

        return days;
    }
}
