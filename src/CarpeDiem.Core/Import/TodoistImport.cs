using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CarpeDiem.Core.Models;
using CarpeDiem.Core.Parsing;
using CarpeDiem.Core.Scheduling;

namespace CarpeDiem.Core.Import;

public sealed record ImportedProject(string SourceId, string Name, string Color, bool IsInbox);

public sealed record ImportedTask(
    string SourceId,
    string? ParentSourceId,
    string? ProjectSourceId,
    string Title,
    string? Description,
    Priority Priority,
    DateOnly? DueDate,
    TimeOnly? DueTime,
    Recurrence? Recurrence,
    List<string> Labels,
    int Order);

/// <summary>
/// Turns Todoist's Sync API response (<c>resource_types=["projects","items"]</c>) into Carpe Diem projects
/// and tasks. Completed, deleted and archived items are skipped.
/// </summary>
public static partial class TodoistImport
{
    private static readonly Dictionary<string, string> Colors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["berry_red"] = "#c2477a", ["red"] = "#d03b2f", ["orange"] = "#e2673a", ["yellow"] = "#d4a017",
        ["olive_green"] = "#8a8d34", ["lime_green"] = "#7ab648", ["green"] = "#3d9970", ["mint_green"] = "#2a9d8f",
        ["teal"] = "#16a085", ["sky_blue"] = "#4f9fd8", ["light_blue"] = "#6fa8dc", ["blue"] = "#4f7cac",
        ["grape"] = "#7b61c4", ["violet"] = "#9b59b6", ["lavender"] = "#a07fd0", ["magenta"] = "#c2477a",
        ["salmon"] = "#e58e73", ["charcoal"] = "#5c5c5c", ["grey"] = "#8a8a8a", ["taupe"] = "#8a6f4d",
    };

    public static (List<ImportedProject> Projects, List<ImportedTask> Tasks) Parse(JsonElement root, DateOnly today, TimeZoneInfo zone)
    {
        var projects = new List<ImportedProject>();
        if (root.TryGetProperty("projects", out var projectArray))
        {
            foreach (var p in projectArray.EnumerateArray())
            {
                if (Bool(p, "is_deleted") || Bool(p, "is_archived"))
                {
                    continue;
                }

                projects.Add(new ImportedProject(
                    Str(p, "id")!,
                    Str(p, "name") ?? "Untitled",
                    Colors.GetValueOrDefault(Str(p, "color") ?? string.Empty, "#4f7cac"),
                    Bool(p, "inbox_project")));
            }
        }

        var tasks = new List<ImportedTask>();
        if (root.TryGetProperty("items", out var itemArray))
        {
            foreach (var item in itemArray.EnumerateArray())
            {
                if (Bool(item, "checked") || Bool(item, "is_deleted"))
                {
                    continue;
                }

                var (title, links) = StripLinks(Str(item, "content") ?? string.Empty);
                if (string.IsNullOrWhiteSpace(title))
                {
                    continue;
                }

                var description = string.Join("\n", new[] { Str(item, "description"), links }.Where(x => !string.IsNullOrWhiteSpace(x)));

                DateOnly? dueDate = null;
                TimeOnly? dueTime = null;
                Recurrence? recurrence = null;
                if (item.TryGetProperty("due", out var due) && due.ValueKind == JsonValueKind.Object)
                {
                    (dueDate, dueTime) = ParseDue(Str(due, "date"), zone);
                    if (Bool(due, "is_recurring") && Str(due, "string") is { Length: > 0 } rule)
                    {
                        recurrence = QuickAddParser.ParseTask("_ " + rule, today).Recurrence;
                    }
                }

                var labels = item.TryGetProperty("labels", out var labelArray) && labelArray.ValueKind == JsonValueKind.Array
                    ? labelArray.EnumerateArray().Select(l => l.GetString()).OfType<string>().ToList()
                    : [];

                tasks.Add(new ImportedTask(
                    Str(item, "id")!,
                    Str(item, "parent_id"),
                    Str(item, "project_id"),
                    title.Trim(),
                    string.IsNullOrWhiteSpace(description) ? null : description,
                    MapPriority(item.TryGetProperty("priority", out var pr) && pr.TryGetInt32(out var n) ? n : 1),
                    dueDate,
                    dueTime,
                    recurrence,
                    labels,
                    item.TryGetProperty("child_order", out var o) && o.TryGetInt32(out var order) ? order : 0));
            }
        }

        return (projects, tasks);
    }

    /// <summary>Todoist's API counts the other way: 4 is "very urgent" (p1 in the app).</summary>
    public static Priority MapPriority(int apiPriority) => apiPriority switch
    {
        4 => Priority.P1,
        3 => Priority.P2,
        2 => Priority.P3,
        _ => Priority.P4,
    };

    /// <summary>"2026-12-07", "2026-12-07T17:00:00" (floating) or "2026-12-07T22:00:00Z" (fixed, converted to the user's zone).</summary>
    public static (DateOnly? Date, TimeOnly? Time) ParseDue(string? value, TimeZoneInfo zone)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return (null, null);
        }

        if (DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return (date, null);
        }

        if (value.EndsWith('Z') && DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var utc))
        {
            var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);
            return (DateOnly.FromDateTime(local), TimeOnly.FromDateTime(local));
        }

        if (DateTime.TryParseExact(value, "yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var floating))
        {
            return (DateOnly.FromDateTime(floating), TimeOnly.FromDateTime(floating));
        }

        return (null, null);
    }

    /// <summary>"Read [the paper](https://x.y)" → ("Read the paper", "https://x.y").</summary>
    private static (string Title, string? Links) StripLinks(string content)
    {
        var links = new List<string>();
        var title = MarkdownLink().Replace(content, m =>
        {
            links.Add(m.Groups[2].Value);
            return m.Groups[1].Value;
        });
        return (title, links.Count == 0 ? null : string.Join("\n", links));
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) ? v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number => v.GetRawText(),
            _ => null,
        } : null;

    private static bool Bool(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && (v.ValueKind == JsonValueKind.True || (v.ValueKind == JsonValueKind.Number && v.GetInt32() != 0));

    [GeneratedRegex(@"\[([^\]]+)\]\((https?://[^)\s]+)\)")]
    private static partial Regex MarkdownLink();
}
