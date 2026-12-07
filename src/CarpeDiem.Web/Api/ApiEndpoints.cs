using CarpeDiem.Core.Abstractions;
using CarpeDiem.Core.Calendar;
using CarpeDiem.Core.Models;
using CarpeDiem.Data;
using CarpeDiem.Web.Services;

namespace CarpeDiem.Web.Api;

/// <summary>
/// A small JSON API for the browser extension (token auth) plus the public calendar feed.
/// </summary>
public static class ApiEndpoints
{
    public sealed record FocusStart(int Minutes, string? Label);

    public static IEndpointRouteBuilder MapCarpeDiemApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1").RequireAuthorization(ApiTokenAuthenticationHandler.Policy);

        api.MapGet("/status", async (IHabitService habits, ITaskService tasks, IFocusService focus, IPreferencesService preferences, ICurrentUser user, IClock clock) =>
            Results.Ok(await BuildStatusAsync(habits, tasks, focus, preferences, user, clock)));

        api.MapPost("/focus/start", async (FocusStart request, IFocusService focus) =>
        {
            var session = await focus.StartAsync(request.Label ?? "Focus", request.Minutes <= 0 ? 25 : request.Minutes);
            return Results.Ok(new { session.Label, endsAt = session.PlannedEnd });
        });

        api.MapPost("/focus/stop", async (IFocusService focus) =>
        {
            await focus.FinishAsync(completed: false);
            return Results.NoContent();
        });

        api.MapPost("/habits/{id:guid}/check-in", async (Guid id, IHabitService habits, IClock clock) =>
        {
            try
            {
                await habits.AddCheckInsAsync(id, clock.Today, 1);
                return Results.NoContent();
            }
            catch (KeyNotFoundException)
            {
                return Results.NotFound();
            }
        });

        // Private calendar feed: subscribe from Google Calendar, Apple Calendar or Outlook.
        app.MapGet("/calendar/{token}.ics", async (string token, AccountLookup lookup, IServiceScopeFactory scopes) =>
        {
            if (await lookup.FindByCalendarTokenAsync(token) is not { } account)
            {
                return Results.NotFound();
            }

            var ics = await UserContextOverride.RunAsAsync(scopes, account, async services =>
            {
                var tasks = services.GetRequiredService<ITaskService>();
                var clock = services.GetRequiredService<IClock>();
                var projects = (await tasks.GetProjectsAsync()).ToDictionary(p => p.Id, p => p.Name);
                var dated = await tasks.QueryAsync(new TaskQuery { DueFrom = clock.Today.AddDays(-30), IncludeSubtasks = true });

                var items = dated.Select(t => new FeedItem(
                    $"task-{t.Id}@carpediem",
                    (t.Priority == Priority.P1 ? "❗ " : string.Empty) + t.Title,
                    string.Join(" · ", new[] { t.ProjectId is { } p ? projects.GetValueOrDefault(p) : "Inbox", t.Labels.Count > 0 ? "@" + string.Join(" @", t.Labels) : null, t.Description }.Where(x => !string.IsNullOrWhiteSpace(x))),
                    t.DueDate!.Value,
                    t.DueTime is { } time ? TimeZoneInfo.ConvertTimeToUtc(t.DueDate.Value.ToDateTime(time), clock.TimeZone) : null));

                return IcsWriter.Write("Carpe Diem", items, clock.UtcNow);
            });

            return Results.Text(ics, "text/calendar; charset=utf-8");
        }).RequireRateLimiting("feeds");

        app.MapGet("/health", () => Results.Ok(new { ok = true }));

        return app;
    }

    /// <summary>Everything the extension needs in one response: today's progress, focus and blocking rules.</summary>
    public static async Task<object> BuildStatusAsync(
        IHabitService habits, ITaskService tasks, IFocusService focus, IPreferencesService preferences, ICurrentUser user, IClock clock)
    {
        var today = clock.Today;
        var overview = await habits.GetOverviewAsync(today);
        var counts = await tasks.GetCountsAsync(today);
        var session = await focus.GetActiveAsync();
        var prefs = await preferences.GetAsync();

        var unlock = overview
            .Where(o => prefs.UnlockHabitIds.Contains(o.Habit.Id))
            .Select(o => new
            {
                id = o.Habit.Id,
                name = o.Habit.Name,
                icon = o.Habit.Icon,
                done = o.Status.IsComplete || o.Status.Skipped || !o.Status.IsDueToday,
            })
            .ToList();

        var focusing = session is not null;
        var habitsPending = unlock.Where(u => !u.done).Select(u => u.name).ToList();
        var blocked = prefs.BlockedSites.Count > 0 && (focusing || habitsPending.Count > 0);
        var reason = focusing
            ? $"Focus session “{session!.Label}” until {Format.Time(TimeOnly.FromDateTime(clock.ToLocal(session.PlannedEnd)))}"
            : habitsPending.Count > 0
                ? $"Finish {Format.JoinNames(habitsPending)} to unlock"
                : null;

        return new
        {
            name = (user as CurrentUser)?.DisplayName,
            today = new
            {
                date = today,
                habitsDone = overview.Count(o => o.Status.IsDueToday && o.Status.IsComplete),
                habitsDue = overview.Count(o => o.Status.IsDueToday),
                tasksDue = counts.DueByToday,
            },
            focus = session is null ? null : new { label = session.Label, endsAt = DateTime.SpecifyKind(session.PlannedEnd, DateTimeKind.Utc) },
            blocking = new { blocked, reason, sites = prefs.BlockedSites, unlock },
        };
    }
}
