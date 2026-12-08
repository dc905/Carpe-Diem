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

    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        var habits = await lookup.AutoCheckInHabitsAsync();
        foreach (var group in habits.GroupBy(h => h.Source, StringComparer.OrdinalIgnoreCase))
        {
            if (AutoCheckIn.ProviderOf(group.Key) is not { } provider || AutoCheckIn.UserOf(group.Key) is not { } user ||
                await ActivityAsync(provider.Key, user, cancellationToken) is not { } activeDays)
            {
                continue;
            }

            foreach (var habit in group)
            {
                await UserContextOverride.RunAsAsync(scopes, habit.Account, async services =>
                {
                    var clock = services.GetRequiredService<IClock>();
                    var active = activeDays(clock.TimeZone);
                    var service = services.GetRequiredService<IHabitService>();
                    if (await service.GetAsync(habit.HabitId) is not { } h)
                    {
                        return 0;
                    }

                    // Today, and yesterday in case the server was asleep at midnight.
                    foreach (var day in new[] { clock.Today.AddDays(-1), clock.Today })
                    {
                        if (day < h.StartDate || !active.Contains(day))
                        {
                            continue;
                        }

                        var existing = await service.GetEntriesAsync(h.Id, day, day);
                        if (existing.GetValueOrDefault(day) > 0 || !await lookup.TryMarkSentAsync(habit.Account.UserId, $"auto:{h.Id:N}:{day:yyyyMMdd}"))
                        {
                            continue;
                        }

                        await service.AddCheckInsAsync(h.Id, day, HabitUnits.DoneAmount(h));
                        logger.LogInformation("Checked in habit {Habit} from {Provider} for {Day}.", h.Id, provider.Name, day);
                    }

                    return 0;
                });
            }
        }
    }

    /// <summary>Downloads a user's recent activity; the result turns it into active days for a given time zone.</summary>
    private async Task<Func<TimeZoneInfo, IReadOnlySet<DateOnly>>?> ActivityAsync(string provider, string user, CancellationToken cancellationToken)
    {
        try
        {
            switch (provider)
            {
                case AutoCheckIn.GitHub:
                    return await FetchGitHubAsync(user, cancellationToken) is { } github ? zone => AutoCheckIn.GitHubActiveDays(github, zone) : null;

                case AutoCheckIn.ChessCom:
                    // This month's and last month's archives, so yesterday is covered on the 1st.
                    var now = DateTime.UtcNow;
                    var months = new[] { now.AddDays(-2), now }.Select(d => (d.Year, d.Month)).Distinct();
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
