using System.Net.Http.Headers;
using System.Text.Json;
using CarpeDiem.Core.Abstractions;
using CarpeDiem.Core.Import;
using CarpeDiem.Core.Models;

namespace CarpeDiem.Web.Services;

/// <summary>
/// One-time import from Todoist: reads everything with one Sync API call using the user's API token
/// (which is used for this request only and never stored), then creates projects and tasks.
/// </summary>
public sealed class TodoistImporter(HttpClient http, ITaskService tasks, IClock clock, ILogger<TodoistImporter> logger)
{
    public sealed record Outcome(int Projects, int Tasks, string? Error);

    public async Task<Outcome> ImportAsync(string apiToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(apiToken))
        {
            return new Outcome(0, 0, "Paste your Todoist API token first.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.todoist.com/api/v1/sync")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["sync_token"] = "*",
                ["resource_types"] = "[\"projects\",\"items\"]",
            }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiToken.Trim());

        JsonDocument document;
        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            if (response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
            {
                return new Outcome(0, 0, "Todoist didn't accept that token. Copy it again from Todoist → Settings → Integrations → Developer.");
            }

            response.EnsureSuccessStatusCode();
            document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogWarning(ex, "Todoist import failed.");
            return new Outcome(0, 0, "Couldn't reach Todoist. Try again in a moment.");
        }

        using (document)
        {
            var (projects, items) = TodoistImport.Parse(document.RootElement, clock.Today, clock.TimeZone);
            return await CreateAsync(projects, items);
        }
    }

    public async Task<Outcome> CreateAsync(IReadOnlyList<ImportedProject> projects, IReadOnlyList<ImportedTask> items)
    {
        // Projects (the Todoist Inbox maps to our Inbox).
        var projectIds = new Dictionary<string, Guid?>();
        var created = 0;
        foreach (var project in projects)
        {
            if (project.IsInbox)
            {
                projectIds[project.SourceId] = null;
                continue;
            }

            var existing = await tasks.FindProjectAsync(project.Name);
            if (existing is null)
            {
                existing = await tasks.AddProjectAsync(project.Name, project.Color);
                created++;
            }

            projectIds[project.SourceId] = existing.Id;
        }

        // Tasks, parents before children.
        var taskIds = new Dictionary<string, Guid>();
        var remaining = items.OrderBy(i => i.Order).ToList();
        var imported = 0;
        while (remaining.Count > 0)
        {
            var ready = remaining.Where(i => i.ParentSourceId is null || taskIds.ContainsKey(i.ParentSourceId) || items.All(x => x.SourceId != i.ParentSourceId)).ToList();
            if (ready.Count == 0)
            {
                ready = remaining.ToList(); // cycles or missing parents: import as top-level
            }

            foreach (var item in ready)
            {
                remaining.Remove(item);
                var task = await tasks.AddAsync(new TodoTask
                {
                    Title = item.Title,
                    Description = item.Description,
                    ProjectId = item.ProjectSourceId is { } p ? projectIds.GetValueOrDefault(p) : null,
                    ParentId = item.ParentSourceId is { } parent && taskIds.TryGetValue(parent, out var parentId) ? parentId : null,
                    Priority = item.Priority,
                    DueDate = item.DueDate,
                    DueTime = item.DueTime,
                    Recurrence = item.Recurrence,
                    Labels = item.Labels,
                });
                taskIds[item.SourceId] = task.Id;
                imported++;
            }
        }

        return new Outcome(created, imported, null);
    }
}
