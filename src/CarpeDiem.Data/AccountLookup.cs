using CarpeDiem.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace CarpeDiem.Data;

/// <summary>Records that "notification X was already sent", so reminders go out once.</summary>
public sealed class SentNotification
{
    public string UserId { get; set; } = string.Empty;

    public string Key { get; set; } = string.Empty;

    public DateTime SentAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Server-wide secrets the app generates for itself (e.g. the push-notification signing key).</summary>
public sealed class AppSecret
{
    public string Name { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;
}

/// <summary>A user found from a token, with what's needed to act on their behalf.</summary>
public sealed record AccountRef(string UserId, string? DisplayName, string? TimeZone);

/// <summary>A habit that checks itself in from another service.</summary>
public sealed record AutoHabit(AccountRef Account, Guid HabitId, string Source);

/// <summary>
/// Lookups that happen before anyone is signed in: API tokens (browser extension), the calendar feed,
/// the public share page and the reminder job. Everything after the lookup goes through the normal
/// per-user services, so no data rules are duplicated here.
/// </summary>
public sealed class AccountLookup(IDbContextFactory<AppDbContext> dbFactory)
{
    public async Task<AccountRef?> FindByApiTokenAsync(string secret)
    {
        if (!secret.StartsWith(ApiTokenService.Marker, StringComparison.Ordinal) || secret.Length > 100)
        {
            return null;
        }

        var hash = ApiTokenService.Hash(secret);
        await using var db = await dbFactory.CreateDbContextAsync();
        var token = await db.ApiTokens.FirstOrDefaultAsync(t => t.TokenHash == hash);
        if (token is null)
        {
            return null;
        }

        // Record use at most every few minutes to avoid a write on every poll.
        if (token.LastUsedAt is null || token.LastUsedAt < DateTime.UtcNow.AddMinutes(-5))
        {
            token.LastUsedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }

        return await FindAsync(db, token.UserId);
    }

    public async Task<AccountRef?> FindByCalendarTokenAsync(string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 64)
        {
            return null;
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var userId = await db.Preferences.Where(p => p.CalendarFeedToken == token).Select(p => p.UserId).FirstOrDefaultAsync();
        return userId is null ? null : await FindAsync(db, userId);
    }

    public async Task<AccountRef?> FindByShareTokenAsync(string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 64)
        {
            return null;
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var userId = await db.Preferences.Where(p => p.ShareToken == token).Select(p => p.UserId).FirstOrDefaultAsync();
        return userId is null ? null : await FindAsync(db, userId);
    }

    /// <summary>Everyone who can receive push notifications.</summary>
    public async Task<IReadOnlyList<AutoHabit>> AutoCheckInHabitsAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var rows = await db.Habits.AsNoTracking()
            .Where(h => h.AutoCheckIn != null && !h.IsArchived)
            .Join(db.Users, h => h.UserId, u => u.Id, (h, u) => new { h.Id, Source = h.AutoCheckIn!, UserId = u.Id, u.DisplayName, u.TimeZone })
            .ToListAsync();
        return rows.Select(r => new AutoHabit(new AccountRef(r.UserId, r.DisplayName, r.TimeZone), r.Id, r.Source)).ToList();
    }

    /// <summary>The (still encrypted) key a user saved for a connected service.</summary>
    public async Task<string?> IntegrationSecretAsync(string userId, string provider)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.IntegrationKeys.Where(k => k.UserId == userId && k.Provider == provider).Select(k => k.Secret).FirstOrDefaultAsync();
    }

    public async Task<IReadOnlyList<AccountRef>> UsersWithPushAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var ids = await db.PushSubscriptions.Select(p => p.UserId).Distinct().ToListAsync();
        return await db.Users.Where(u => ids.Contains(u.Id))
            .Select(u => new AccountRef(u.Id, u.DisplayName, u.TimeZone))
            .ToListAsync();
    }

    public async Task<IReadOnlyList<PushSubscription>> PushSubscriptionsAsync(string userId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.PushSubscriptions.AsNoTracking().Where(p => p.UserId == userId).ToListAsync();
    }

    public async Task RemovePushSubscriptionAsync(Guid id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.PushSubscriptions.Where(p => p.Id == id).ExecuteDeleteAsync();
    }

    /// <summary>Marks a notification as sent. Returns false if it had already been sent (so it's skipped).</summary>
    public async Task<bool> IsMarkedAsync(string userId, string key)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.SentNotifications.AnyAsync(n => n.UserId == userId && n.Key == key);
    }

    public async Task<bool> TryMarkSentAsync(string userId, string key)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await db.SentNotifications.AnyAsync(n => n.UserId == userId && n.Key == key))
        {
            return false;
        }

        db.SentNotifications.Add(new SentNotification { UserId = userId, Key = key });
        try
        {
            await db.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException)
        {
            return false; // another instance got there first
        }
    }

    public async Task PruneSentAsync(TimeSpan olderThan)
    {
        var cutoff = DateTime.UtcNow - olderThan;
        await using var db = await dbFactory.CreateDbContextAsync();
        // "autoinit:" markers record that an integration's history was already imported; they're kept for good.
        await db.SentNotifications.Where(n => n.SentAt < cutoff && !n.Key.StartsWith("autoinit:")).ExecuteDeleteAsync();
    }

    public async Task<string?> GetSecretAsync(string name)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.AppSecrets.Where(s => s.Name == name).Select(s => s.Value).FirstOrDefaultAsync();
    }

    /// <summary>Stores a secret unless one already exists; returns whichever value is stored.</summary>
    public async Task<string> GetOrAddSecretAsync(string name, Func<string> create)
    {
        if (await GetSecretAsync(name) is { } existing)
        {
            return existing;
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        db.AppSecrets.Add(new AppSecret { Name = name, Value = create() });
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Created concurrently; fall through and read the winner.
        }

        return (await GetSecretAsync(name))!;
    }

    private static async Task<AccountRef?> FindAsync(AppDbContext db, string userId) =>
        await db.Users.Where(u => u.Id == userId)
            .Select(u => new AccountRef(u.Id, u.DisplayName, u.TimeZone))
            .FirstOrDefaultAsync();
}
