using System.Security.Cryptography;
using CarpeDiem.Core.Abstractions;
using CarpeDiem.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace CarpeDiem.Data;

public sealed class JournalService(IDbContextFactory<AppDbContext> dbFactory, ICurrentUser user, ChangeHub changes) : IJournalService
{
    public async Task<DailyEntry?> GetAsync(DateOnly date)
    {
        var userId = user.UserId;
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.DailyEntries.AsNoTracking().FirstOrDefaultAsync(e => e.UserId == userId && e.Date == date);
    }

    public async Task<IReadOnlyList<DailyEntry>> GetRangeAsync(DateOnly from, DateOnly to)
    {
        var userId = user.UserId;
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.DailyEntries.AsNoTracking()
            .Where(e => e.UserId == userId && e.Date >= from && e.Date <= to)
            .OrderBy(e => e.Date)
            .ToListAsync();
    }

    public async Task SaveAsync(DateOnly date, int? mood, string? note)
    {
        var userId = user.UserId;
        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim()[..Math.Min(note.Trim().Length, 2000)];
        mood = mood is >= 1 and <= 5 ? mood : null;

        await using var db = await dbFactory.CreateDbContextAsync();
        var entry = await db.DailyEntries.FirstOrDefaultAsync(e => e.UserId == userId && e.Date == date);
        if (mood is null && note is null)
        {
            if (entry is not null)
            {
                db.DailyEntries.Remove(entry);
            }
        }
        else
        {
            if (entry is null)
            {
                entry = new DailyEntry { UserId = userId, Date = date };
                db.DailyEntries.Add(entry);
            }

            entry.Mood = mood;
            entry.Note = note;
            entry.UpdatedAt = DateTime.UtcNow;
        }

        await db.SaveChangesAsync();
        changes.Publish(userId);
    }
}

public sealed class FocusService(
    IDbContextFactory<AppDbContext> dbFactory,
    ICurrentUser user,
    IClock clock,
    IHabitService habits,
    ChangeHub changes) : IFocusService
{
    public async Task<FocusSession?> GetActiveAsync()
    {
        await SettleExpiredAsync();
        var userId = user.UserId;
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.FocusSessions.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId && s.EndedAt == null);
    }

    public async Task<FocusSession> StartAsync(string label, int minutes, Guid? habitId = null, Guid? taskId = null)
    {
        await FinishAsync(completed: false);
        var session = new FocusSession
        {
            UserId = user.UserId,
            Label = string.IsNullOrWhiteSpace(label) ? "Focus" : label.Trim()[..Math.Min(label.Trim().Length, 120)],
            PlannedMinutes = Math.Clamp(minutes, 1, 600),
            StartedAt = clock.UtcNow,
            HabitId = habitId,
            TaskId = taskId,
        };

        await using var db = await dbFactory.CreateDbContextAsync();
        db.FocusSessions.Add(session);
        await db.SaveChangesAsync();
        changes.Publish(session.UserId);
        return session;
    }

    public async Task<FocusSession?> FinishAsync(bool completed)
    {
        await SettleExpiredAsync();
        var userId = user.UserId;
        await using var db = await dbFactory.CreateDbContextAsync();
        var session = await db.FocusSessions.FirstOrDefaultAsync(s => s.UserId == userId && s.EndedAt == null);
        if (session is null)
        {
            return null;
        }

        session.EndedAt = clock.UtcNow;
        session.Completed = completed;
        await db.SaveChangesAsync();
        await CreditHabitAsync(session);
        changes.Publish(userId);
        return session;
    }

    public async Task<IReadOnlyList<FocusSession>> GetSinceAsync(DateTime sinceUtc)
    {
        await SettleExpiredAsync();
        var userId = user.UserId;
        var since = DateTime.SpecifyKind(sinceUtc, DateTimeKind.Utc);
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.FocusSessions.AsNoTracking()
            .Where(s => s.UserId == userId && s.StartedAt >= since)
            .OrderByDescending(s => s.StartedAt)
            .ToListAsync();
    }

    /// <summary>A session whose timer ran out while nobody was looking counts as completed.</summary>
    private async Task SettleExpiredAsync()
    {
        var userId = user.UserId;
        var now = clock.UtcNow;
        await using var db = await dbFactory.CreateDbContextAsync();
        var open = await db.FocusSessions.Where(s => s.UserId == userId && s.EndedAt == null).ToListAsync();
        var expired = open.Where(s => s.PlannedEnd <= now).ToList();
        if (expired.Count == 0)
        {
            return;
        }

        foreach (var session in expired)
        {
            session.EndedAt = session.PlannedEnd;
            session.Completed = true;
        }

        await db.SaveChangesAsync();
        foreach (var session in expired)
        {
            await CreditHabitAsync(session);
        }
    }

    private async Task CreditHabitAsync(FocusSession session)
    {
        if (!session.Completed || session.HabitId is not { } habitId)
        {
            return;
        }

        var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(session.EndedAt ?? clock.UtcNow, DateTimeKind.Utc), clock.TimeZone));
        try
        {
            await habits.AddCheckInsAsync(habitId, day, 1);
        }
        catch (KeyNotFoundException)
        {
            // The habit was deleted meanwhile.
        }
    }
}

public sealed class PreferencesService(IDbContextFactory<AppDbContext> dbFactory, ICurrentUser user, ChangeHub changes) : IPreferencesService
{
    public async Task<UserPreferences> GetAsync()
    {
        var userId = user.UserId;
        await using var db = await dbFactory.CreateDbContextAsync();
        var prefs = await db.Preferences.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId)
            ?? new UserPreferences { UserId = userId };
        return MigrateCalendars(prefs);
    }

    /// <summary>Accounts from before multiple calendars had one link; present it as the first calendar.</summary>
    public static UserPreferences MigrateCalendars(UserPreferences prefs)
    {
        if (prefs.Calendars.Count == 0 && !string.IsNullOrWhiteSpace(prefs.ExternalCalendarUrl))
        {
            prefs.Calendars = [new CalendarLink("Calendar", prefs.ExternalCalendarUrl, CalendarLink.Palette[0])];
        }

        prefs.ExternalCalendarUrl = null;
        return prefs;
    }

    public Task SaveAsync(UserPreferences preferences) => UpdateAsync(p =>
    {
        p.FocusStartShortcut = Clean(preferences.FocusStartShortcut, 100);
        p.FocusEndShortcut = Clean(preferences.FocusEndShortcut, 100);
        p.BlockedSites = preferences.BlockedSites
            .Select(NormalizeSite)
            .Where(s => s.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(100)
            .ToList();
        p.UnlockHabitIds = preferences.UnlockHabitIds.Distinct().ToList();
        p.ExternalCalendarUrl = null;
        p.Calendars = CleanCalendars(preferences.Calendars);
        p.SharedHabitIds = preferences.SharedHabitIds.Distinct().ToList();
        p.TaskReminderLeadMinutes = Math.Clamp(preferences.TaskReminderLeadMinutes, 0, 24 * 60);
        p.MorningBriefTime = preferences.MorningBriefTime;
        p.EveningCheckInTime = preferences.EveningCheckInTime;
    });

    public static List<CalendarLink> CleanCalendars(IEnumerable<CalendarLink> calendars) => calendars
        .Where(c => !string.IsNullOrWhiteSpace(c.Url))
        .Select((c, i) => new CalendarLink(
            Clean(c.Name, 40) ?? "Calendar",
            c.Url.Trim()[..Math.Min(c.Url.Trim().Length, 2000)],
            System.Text.RegularExpressions.Regex.IsMatch(c.Color ?? string.Empty, "^#[0-9a-fA-F]{6}$") ? c.Color! : CalendarLink.Palette[i % CalendarLink.Palette.Length]))
        .DistinctBy(c => c.Url, StringComparer.OrdinalIgnoreCase)
        .Take(CalendarLink.MaxCount)
        .ToList();

    public async Task<string> ResetCalendarTokenAsync()
    {
        var token = NewToken();
        await UpdateAsync(p => p.CalendarFeedToken = token);
        return token;
    }

    public async Task<string?> SetSharingAsync(bool enabled)
    {
        var token = enabled ? NewToken() : null;
        await UpdateAsync(p => p.ShareToken = token);
        return token;
    }

    /// <summary>"https://www.YouTube.com/watch?v=1" → "youtube.com".</summary>
    public static string NormalizeSite(string site)
    {
        var value = site.Trim().ToLowerInvariant();
        if (value.Contains("://", StringComparison.Ordinal) && Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            value = uri.Host;
        }

        value = value.Split('/', '?', '#')[0];
        if (value.StartsWith("www.", StringComparison.Ordinal))
        {
            value = value[4..];
        }

        return value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-') && value.Contains('.') ? value : string.Empty;
    }

    internal static string NewToken() => Base64Url(RandomNumberGenerator.GetBytes(24));

    internal static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string? Clean(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim()[..Math.Min(value.Trim().Length, max)];

    private async Task UpdateAsync(Action<UserPreferences> change)
    {
        var userId = user.UserId;
        await using var db = await dbFactory.CreateDbContextAsync();
        var prefs = await db.Preferences.FirstOrDefaultAsync(p => p.UserId == userId);
        if (prefs is null)
        {
            prefs = new UserPreferences { UserId = userId };
            db.Preferences.Add(prefs);
        }

        change(prefs);
        await db.SaveChangesAsync();
        changes.Publish(userId);
    }
}

public sealed class ApiTokenService(IDbContextFactory<AppDbContext> dbFactory, ICurrentUser user) : IApiTokenService
{
    public const string Marker = "cd_";

    public async Task<(ApiToken Token, string Secret)> CreateAsync(string name)
    {
        var secret = Marker + PreferencesService.NewToken();
        var token = new ApiToken
        {
            UserId = user.UserId,
            Name = string.IsNullOrWhiteSpace(name) ? "Browser extension" : name.Trim()[..Math.Min(name.Trim().Length, 80)],
            Prefix = secret[..10],
            TokenHash = Hash(secret),
        };

        await using var db = await dbFactory.CreateDbContextAsync();
        db.ApiTokens.Add(token);
        await db.SaveChangesAsync();
        return (token, secret);
    }

    public async Task<IReadOnlyList<ApiToken>> ListAsync()
    {
        var userId = user.UserId;
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.ApiTokens.AsNoTracking().Where(t => t.UserId == userId).OrderByDescending(t => t.CreatedAt).ToListAsync();
    }

    public async Task RevokeAsync(Guid id)
    {
        var userId = user.UserId;
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.ApiTokens.Where(t => t.UserId == userId && t.Id == id).ExecuteDeleteAsync();
    }

    /// <summary>SHA-256 of the token: tokens are long and random, so a plain hash is enough and keeps lookups indexable.</summary>
    public static string Hash(string secret) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(secret)));
}

public sealed class PushSubscriptionService(IDbContextFactory<AppDbContext> dbFactory, ICurrentUser user) : IPushSubscriptionService
{
    public async Task SaveAsync(string endpoint, string p256dh, string auth, string? device)
    {
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("Push endpoints must be https URLs.", nameof(endpoint));
        }

        var userId = user.UserId;
        await using var db = await dbFactory.CreateDbContextAsync();
        var existing = await db.PushSubscriptions.FirstOrDefaultAsync(s => s.Endpoint == endpoint);
        if (existing is null)
        {
            db.PushSubscriptions.Add(new PushSubscription { UserId = userId, Endpoint = endpoint, P256dh = p256dh, Auth = auth, Device = device });
        }
        else
        {
            existing.UserId = userId;
            existing.P256dh = p256dh;
            existing.Auth = auth;
            existing.Device = device;
        }

        await db.SaveChangesAsync();
    }

    public async Task RemoveAsync(string endpoint)
    {
        var userId = user.UserId;
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.PushSubscriptions.Where(s => s.UserId == userId && s.Endpoint == endpoint).ExecuteDeleteAsync();
    }

    public async Task<IReadOnlyList<PushSubscription>> ListAsync()
    {
        var userId = user.UserId;
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.PushSubscriptions.AsNoTracking().Where(s => s.UserId == userId).OrderBy(s => s.CreatedAt).ToListAsync();
    }
}

public sealed class WeeklyReviewStore(IDbContextFactory<AppDbContext> dbFactory, ICurrentUser user) : IWeeklyReviewStore
{
    public async Task<WeeklyReview?> GetAsync(DateOnly weekStart)
    {
        var userId = user.UserId;
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.WeeklyReviews.AsNoTracking().FirstOrDefaultAsync(r => r.UserId == userId && r.WeekStart == weekStart);
    }

    public async Task SaveAsync(DateOnly weekStart, string text)
    {
        text = CarpeDiem.Core.Rules.HabitRules.Fit(text, 8000);
        var userId = user.UserId;
        await using var db = await dbFactory.CreateDbContextAsync();
        var review = await db.WeeklyReviews.FirstOrDefaultAsync(r => r.UserId == userId && r.WeekStart == weekStart);
        if (review is null)
        {
            db.WeeklyReviews.Add(new WeeklyReview { UserId = userId, WeekStart = weekStart, Text = text });
        }
        else
        {
            review.Text = text;
            review.GeneratedAt = DateTime.UtcNow;
        }

        await db.SaveChangesAsync();
    }
}

public sealed class FriendService(IDbContextFactory<AppDbContext> dbFactory, ICurrentUser user) : IFriendService
{
    public async Task<IReadOnlyList<Friend>> ListAsync()
    {
        var userId = user.UserId;
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Friends.AsNoTracking().Where(f => f.UserId == userId).OrderBy(f => f.AddedAt).ToListAsync();
    }

    public async Task<Friend?> AddAsync(string shareToken, string? nickname)
    {
        var token = CarpeDiem.Core.Rules.ShareLink.TokenFrom(shareToken);
        var userId = user.UserId;
        if (token is null)
        {
            return null;
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        if (await db.Friends.CountAsync(f => f.UserId == userId) >= Friend.MaxCount ||
            await db.Friends.AnyAsync(f => f.UserId == userId && f.ShareToken == token))
        {
            return null;
        }

        var friend = new Friend { UserId = userId, ShareToken = token, Nickname = Clean(nickname) };
        db.Friends.Add(friend);
        await db.SaveChangesAsync();
        return friend;
    }

    public async Task RenameAsync(Guid id, string? nickname)
    {
        var userId = user.UserId;
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.Friends.Where(f => f.Id == id && f.UserId == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(f => f.Nickname, Clean(nickname)));
    }

    public async Task RemoveAsync(Guid id)
    {
        var userId = user.UserId;
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.Friends.Where(f => f.Id == id && f.UserId == userId).ExecuteDeleteAsync();
    }

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim()[..Math.Min(value.Trim().Length, 60)];
}

public sealed class IntegrationKeyService(IDbContextFactory<AppDbContext> dbFactory, ICurrentUser user) : IIntegrationKeyService
{
    public async Task<bool> HasAsync(string provider)
    {
        var userId = user.UserId;
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.IntegrationKeys.AnyAsync(k => k.UserId == userId && k.Provider == provider);
    }

    public async Task SetAsync(string provider, string protectedSecret)
    {
        var userId = user.UserId;
        await using var db = await dbFactory.CreateDbContextAsync();
        var key = await db.IntegrationKeys.FirstOrDefaultAsync(k => k.UserId == userId && k.Provider == provider);
        if (key is null)
        {
            db.IntegrationKeys.Add(new IntegrationKey { UserId = userId, Provider = provider, Secret = protectedSecret });
        }
        else
        {
            key.Secret = protectedSecret;
            key.UpdatedAt = DateTime.UtcNow;
        }

        await db.SaveChangesAsync();
    }

    public async Task RemoveAsync(string provider)
    {
        var userId = user.UserId;
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.IntegrationKeys.Where(k => k.UserId == userId && k.Provider == provider).ExecuteDeleteAsync();
    }
}
