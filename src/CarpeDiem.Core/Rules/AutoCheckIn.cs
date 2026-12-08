using System.Text.Json;
using System.Text.RegularExpressions;

namespace CarpeDiem.Core.Rules;

/// <summary>
/// Automatic check-ins from other services. A habit's <c>AutoCheckIn</c> is stored as <c>provider:value</c>,
/// for now only <c>github:username</c>: the habit is checked in on each day with a push to a public repository.
/// </summary>
public static partial class AutoCheckIn
{
    public const string GitHub = "github";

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
        if (parts.Length != 2 || !parts[0].Equals(GitHub, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var user = GitHubUser(parts[1]);
        return user is null ? null : $"{GitHub}:{user}";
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
