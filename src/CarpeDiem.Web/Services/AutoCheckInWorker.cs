using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CarpeDiem.Core.Abstractions;
using CarpeDiem.Core.Rules;
using CarpeDiem.Data;

namespace CarpeDiem.Web.Services;

/// <summary>
/// Every 15 minutes: checks in habits linked to GitHub, Chess.com or LeetCode on the days their owner was active there.
/// Each habit is checked in at most once per day, so clearing an automatic check-in by hand sticks.
/// </summary>
public sealed class AutoCheckInWorker(
    IServiceScopeFactory scopes,
    AccountLookup lookup,
    IHttpClientFactory httpFactory,
    IConfiguration configuration,
    Microsoft.AspNetCore.DataProtection.IDataProtectionProvider protection,
    ILogger<AutoCheckInWorker> logger) : BackgroundService
{
    public const string HttpClientName = "github";
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    // GitHub allows 60 anonymous requests an hour per server; ETags make unchanged feeds free.
    private readonly Dictionary<string, (string ETag, string Json)> _feeds = new(StringComparer.OrdinalIgnoreCase);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Automatic check-ins failed; trying again later.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>How far back history is imported the first time a habit is connected.</summary>
    public const int BackfillDays = 90;

    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        var habits = await lookup.AutoCheckInHabitsAsync();

        // Public usernames are fetched once for everyone who follows them; private keys once per account.
        var groups = habits
            .Select(h => (Habit: h, Provider: AutoCheckIn.ProviderOf(h.Source)))
            .Where(x => x.Provider is not null)
            .GroupBy(x => x.Provider!.NeedsKey ? $"{x.Habit.Source}|{x.Habit.Account.UserId}" : x.Habit.Source.ToLowerInvariant());

        foreach (var group in groups)
        {
            var provider = group.First().Provider!;
            var first = group.First().Habit;
            var user = AutoCheckIn.UserOf(first.Source)!;

            // Habits connected for the first time import their recent history too.
            var fresh = new HashSet<Guid>();
            foreach (var (habit, _) in group)
            {
                if (!await lookup.IsMarkedAsync(habit.Account.UserId, InitKey(habit)))
                {
                    fresh.Add(habit.HabitId);
                }
            }

            if (await ActivityAsync(provider.Key, user, first.Account.UserId, deep: fresh.Count > 0, cancellationToken) is not { } activeDays)
            {
                continue;
            }

            foreach (var (habit, _) in group)
            {
                var backfill = fresh.Contains(habit.HabitId);
                await UserContextOverride.RunAsAsync(scopes, habit.Account, async services =>
                {
                    var clock = services.GetRequiredService<IClock>();
                    var active = activeDays(clock.TimeZone);
                    var service = services.GetRequiredService<IHabitService>();
                    if (await service.GetAsync(habit.HabitId) is not { } h)
                    {
                        return 0;
                    }

                    // Usually today and yesterday (in case the server slept through midnight);
                    // the first time, the last 90 days, which also moves the start date back.
                    var from = backfill ? clock.Today.AddDays(-BackfillDays) : clock.Today.AddDays(-1);
                    var days = active.Where(d => d >= from && d <= clock.Today && (backfill || d >= h.StartDate)).Order().ToList();
                    if (days.Count > 0)
                    {
                        var existing = await service.GetEntriesAsync(h.Id, days[0], clock.Today);
                        foreach (var day in days)
                        {
                            if (existing.GetValueOrDefault(day) > 0 || !await lookup.TryMarkSentAsync(habit.Account.UserId, $"auto:{h.Id:N}:{day:yyyyMMdd}"))
                            {
                                continue;
                            }

                            await service.AddCheckInsAsync(h.Id, day, HabitUnits.DoneAmount(h));
                        }

                        logger.LogInformation("Synced {Count} day(s) of {Provider} activity into habit {Habit}.", days.Count, provider.Name, h.Id);
                    }

                    if (backfill)
                    {
                        await lookup.TryMarkSentAsync(habit.Account.UserId, InitKey(habit));
                    }

                    return 0;
                });
            }
        }
    }

    private static string InitKey(AutoHabit habit) => $"autoinit:{habit.HabitId:N}:{habit.Source.ToLowerInvariant()}";

    /// <summary>Downloads a user's recent activity; the result turns it into active days for a given time zone.</summary>
    private async Task<Func<TimeZoneInfo, IReadOnlySet<DateOnly>>?> ActivityAsync(string provider, string user, string ownerId, bool deep, CancellationToken cancellationToken)
    {
        try
        {
            switch (provider)
            {
                case AutoCheckIn.GitHub:
                    return await FetchGitHubAsync(user, cancellationToken) is { } github ? zone => AutoCheckIn.GitHubActiveDays(github, zone) : null;

                case AutoCheckIn.ChessCom:
                    // This month's and last month's archives (so yesterday is covered on the 1st), or ~90 days the first time.
                    var now = DateTime.UtcNow;
                    var back = deep ? BackfillDays + 1 : 2;
                    var months = Enumerable.Range(0, back + 1).Select(i => now.AddDays(-i)).Select(d => (d.Year, d.Month)).Distinct();
                    var archives = new List<string>();
                    foreach (var (year, month) in months)
                    {
                        if (await GetAsync($"https://api.chess.com/pub/player/{Uri.EscapeDataString(user)}/games/{year}/{month:00}", cancellationToken) is { } json)
                        {
                            archives.Add(json);
                        }
                    }

                    return archives.Count == 0 ? null : zone => archives.SelectMany(a => AutoCheckIn.ChessComActiveDays(a, zone)).ToHashSet();

                case AutoCheckIn.LeetCode:
                    using (var request = new HttpRequestMessage(HttpMethod.Post, "https://leetcode.com/graphql"))
                    {
                        request.Headers.UserAgent.ParseAdd("CarpeDiem/1.0");
                        request.Headers.Referrer = new Uri("https://leetcode.com/");
                        request.Content = JsonContent.Create(new
                        {
                            query = "query($u:String!){matchedUser(username:$u){submissionCalendar}}",
                            variables = new { u = user },
                        });
                        using var response = await httpFactory.CreateClient(HttpClientName).SendAsync(request, cancellationToken);
                        if (!response.IsSuccessStatusCode)
                        {
                            logger.LogInformation("LeetCode answered {Status} for {User}.", (int)response.StatusCode, user);
                            return null;
                        }

                        var leetcode = await response.Content.ReadAsStringAsync(cancellationToken);
                        return _ => AutoCheckIn.LeetCodeActiveDays(leetcode);
                    }

                case AutoCheckIn.Hevy:
                    return await FetchHevyAsync(ownerId, deep, cancellationToken);

                default:
                    return null;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            logger.LogInformation(ex, "Couldn't read {Provider} activity for {User}.", provider, user);
            return null;
        }
    }

    /// <summary>Hevy: the account's saved key, workouts page by page (10 a page) until the window is covered.</summary>
    private async Task<Func<TimeZoneInfo, IReadOnlySet<DateOnly>>?> FetchHevyAsync(string ownerId, bool deep, CancellationToken cancellationToken)
    {
        if (await lookup.IntegrationSecretAsync(ownerId, AutoCheckIn.Hevy) is not { } stored || HevyKeys.Unprotect(protection, stored) is not { } key)
        {
            return null;
        }

        var pages = new List<string>();
        var cutoff = DateTime.UtcNow.AddDays(-(deep ? BackfillDays : 2));
        for (var page = 1; page <= (deep ? 15 : 2); page++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.hevyapp.com/v1/workouts?page={page}&pageSize=10");
            request.Headers.Add("api-key", key);
            request.Headers.Accept.ParseAdd("application/json");
            using var response = await httpFactory.CreateClient(HttpClientName).SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogInformation("Hevy answered {Status}.", (int)response.StatusCode);
                break;
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            pages.Add(json);
            var (_, oldest, pageCount) = AutoCheckIn.HevyWorkouts(json, TimeZoneInfo.Utc);
            if (page >= pageCount || oldest is null || oldest < cutoff)
            {
                break;
            }
        }

        return pages.Count == 0 ? null : zone => pages.SelectMany(p => AutoCheckIn.HevyWorkouts(p, zone).Days).ToHashSet();
    }

    private async Task<string?> GetAsync(string url, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("CarpeDiem/1.0 (habit tracker)");
        using var response = await httpFactory.CreateClient(HttpClientName).SendAsync(request, cancellationToken);
        return response.IsSuccessStatusCode ? await response.Content.ReadAsStringAsync(cancellationToken) : null;
    }

    private async Task<string?> FetchGitHubAsync(string user, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/users/{Uri.EscapeDataString(user)}/events/public?per_page=100");
        request.Headers.UserAgent.ParseAdd("CarpeDiem/1.0");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        if (configuration["GitHub:Token"] is { Length: > 0 } token)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (_feeds.TryGetValue(user, out var cached))
        {
            request.Headers.IfNoneMatch.ParseAdd(cached.ETag);
        }

        try
        {
            using var response = await httpFactory.CreateClient(HttpClientName).SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotModified && cached.Json is not null)
            {
                return cached.Json;
            }

            if (!response.IsSuccessStatusCode)
            {
                logger.LogInformation("GitHub answered {Status} for {User}.", (int)response.StatusCode, user);
                return null;
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            if (response.Headers.ETag is { } etag)
            {
                _feeds[user] = (etag.ToString(), json);
            }

            return json;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogInformation(ex, "Couldn't reach GitHub for {User}.", user);
            return null;
        }
    }
}
