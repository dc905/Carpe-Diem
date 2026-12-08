using CarpeDiem.Core.Abstractions;
using CarpeDiem.Core.Calendar;
using CarpeDiem.Core.Models;
using CarpeDiem.Core.Parsing;
using CarpeDiem.Core.Rules;
using CarpeDiem.Data;
using CarpeDiem.Web.Services;

namespace CarpeDiem.Web.Api;

/// <summary>
/// A small JSON API for the browser extension (token auth) plus the public calendar feed.
/// </summary>
public static class ApiEndpoints
{
    public sealed record FocusStart(int Minutes, string? Label);

    public sealed record TextRequest(string? Text);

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
                var habit = await habits.GetAsync(id) ?? throw new KeyNotFoundException();
                await habits.AddCheckInsAsync(id, clock.Today, HabitUnits.TapAmount(habit));
                return Results.NoContent();
            }
            catch (KeyNotFoundException)
            {
                return Results.NotFound();
            }
        });

        // Siri and Shortcuts: quick-add a task (or a habit) with the same syntax as the app's add bar.
        api.MapPost("/add", async (TextRequest request, ITaskService tasks, IHabitService habits, IClock clock) =>
        {
            var text = request.Text?.Trim() ?? string.Empty;
            if (text.Length == 0)
            {
                return Results.BadRequest(new { message = "Say what to add." });
            }

            if (text.StartsWith("habit ", StringComparison.OrdinalIgnoreCase))
            {
                var draft = QuickAddParser.ParseHabit(text[6..]);
                draft = draft with { Name = draft.Name.Length > 0 ? char.ToUpper(draft.Name[0]) + draft.Name[1..] : draft.Name };
                if (draft.Name.Length == 0)
                {
                    return Results.BadRequest(new { message = "What should the habit be called?" });
                }

                var count = (await habits.GetHabitsAsync(includeArchived: true)).Count;
                await habits.CreateAsync(new Habit
                {
                    Name = draft.Name,
                    Recurrence = draft.Recurrence,
                    TimesPerPeriod = draft.TimesPerPeriod,
                    StartDate = clock.Today,
                    Icon = HabitPalette.GuessIcon(draft.Name),
                    Color = HabitPalette.Next(count),
                });
                return Results.Ok(new { message = $"New habit: {draft.Name}." });
            }

            var task = QuickAddParser.ParseTask(text, clock.Today);
            if (string.IsNullOrWhiteSpace(task.Title))
            {
                return Results.BadRequest(new { message = "I couldn't find a task in that." });
            }

            var projectId = task.Project is { } name ? (await tasks.FindProjectAsync(name) ?? await tasks.AddProjectAsync(name)).Id : (Guid?)null;
            await tasks.AddAsync(new TodoTask
            {
                Title = task.Title,
                Priority = task.Priority ?? Priority.P4,
                ProjectId = projectId,
                DueDate = task.DueDate,
                DueTime = task.DueTime,
                Recurrence = task.Recurrence,
                Labels = task.Labels.ToList(),
            });

            var when = task.DueDate is { } due ? $" {DueWords(due, clock.Today)}{(task.DueTime is { } t ? " at " + Format.Time(t) : string.Empty)}" : string.Empty;
            return Results.Ok(new { message = $"Added “{task.Title}”{when}." });
        });

        // Siri: "check in Gym". Matches the habit by name, forgivingly.
        api.MapPost("/check-in", async (TextRequest request, IHabitService habits, IClock clock) =>
        {
            var all = await habits.GetHabitsAsync();
            if (HabitMatcher.Find(all, request.Text) is not { } habit)
            {
                var names = Format.JoinNames(all.Select(h => h.Name).Take(6).ToList());
                return Results.NotFound(new { message = all.Count == 0 ? "You don't have any habits yet." : $"I couldn't find that habit. You have {names}." });
            }

            var before = (await habits.GetOverviewAsync(clock.Today)).First(o => o.Habit.Id == habit.Id).Status;
            if (before.IsComplete)
            {
                return Results.Ok(new { message = $"{HabitIcons.AsText(habit.Icon)} {habit.Name} is already done for {(before.Target > 1 || !before.IsDueToday ? "this period" : "today")}. {(before.Streak > 1 ? $"{before.Streak} in a row 🔥" : string.Empty)}".Trim() });
            }

            await habits.AddCheckInsAsync(habit.Id, clock.Today, HabitUnits.TapAmount(habit));
            var status = (await habits.GetOverviewAsync(clock.Today)).First(o => o.Habit.Id == habit.Id).Status;
            var unit = HabitUnits.Of(habit);
            var progress = status.Target > 1 && !status.IsComplete
                ? unit.Key is null ? $" {status.Done} of {status.Target} done." : $" {HabitUnits.Format(status.Done, unit, false)} of {HabitUnits.Format(status.Target, unit)}."
                : string.Empty;
            var streak = status.Streak > 1 ? $" {status.Streak} in a row 🔥" : string.Empty;
            return Results.Ok(new { message = $"{HabitIcons.AsText(habit.Icon)} {habit.Name} {(unit.Key is null ? "checked in" : "+" + HabitUnits.Format(HabitUnits.TapAmount(habit), unit))}.{progress}{streak}".Trim() });
        });

        // Siri: "what's left today?"
        api.MapGet("/today", async (IHabitService habits, ITaskService tasks, IClock clock) =>
        {
            var today = clock.Today;
            var overview = await habits.GetOverviewAsync(today);
            var left = overview.Where(o => o.Status.IsDueToday && !o.Status.IsComplete && !o.Status.Skipped).Select(o => o.Habit.Name).ToList();
            var due = await tasks.QueryAsync(new TaskQuery { DueTo = today });

            var parts = new List<string>();
            parts.Add(left.Count == 0 ? "All habits done for today." : $"Habits left: {Format.JoinNames(left)}.");
            parts.Add(due.Count == 0
                ? "No tasks due."
                : $"{Format.Plural(due.Count, "task")} due: {Format.JoinNames(due.Take(5).Select(t => t.Title).ToList())}{(due.Count > 5 ? " and more" : string.Empty)}.");

            return Results.Ok(new
            {
                message = string.Join(" ", parts),
                habitsLeft = left,
                tasksDue = due.Select(t => t.Title),
            });
        });

        api.MapGet("/habits", async (IHabitService habits, IClock clock) =>
            Results.Ok((await habits.GetOverviewAsync(clock.Today)).Select(o => new
            {
                id = o.Habit.Id,
                name = o.Habit.Name,
                icon = HabitIcons.AsText(o.Habit.Icon),
                done = o.Status.IsComplete,
                due = o.Status.IsDueToday,
                streak = o.Status.Streak,
            })));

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

    private static string DueWords(DateOnly due, DateOnly today) => Format.Due(due, today) switch
    {
        "Today" => "for today",
        "Tomorrow" => "for tomorrow",
        var other when due.DayNumber - today.DayNumber is > 1 and < 7 => "for " + other,
        var other => "for " + other,
    };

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
                icon = HabitIcons.AsText(o.Habit.Icon),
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
