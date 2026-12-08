using CarpeDiem.Core.Abstractions;
using CarpeDiem.Data;

namespace CarpeDiem.Web.Services;

/// <summary>Someone's shared habits as their friends see them.</summary>
public sealed record SharedProfile(string Name, DateOnly Today, IReadOnlyList<HabitOverview> Habits)
{
    public int DueToday => Habits.Count(h => h.Status.IsDueToday);

    public int DoneToday => Habits.Count(h => h.Status.IsDueToday && h.Status.IsComplete);

    /// <summary>Leaderboard score: the sum of current streaks across shared habits.</summary>
    public int StreakTotal => Habits.Sum(h => h.Status.Streak);
}

/// <summary>Loads shared streaks for the public share page and the friends page.</summary>
public sealed class SharedStreaks(AccountLookup lookup, IServiceScopeFactory scopes)
{
    /// <summary>The habits shared behind a share link, or null if the link is off or was replaced.</summary>
    public async Task<SharedProfile?> LoadAsync(string token)
    {
        if (await lookup.FindByShareTokenAsync(token) is not { } account)
        {
            return null;
        }

        return await UserContextOverride.RunAsAsync(scopes, account, services => LoadForCurrentAsync(services, account.DisplayName));
    }

    /// <summary>The current user's shared habits, so they can see themselves on the leaderboard.</summary>
    public static async Task<SharedProfile> LoadForCurrentAsync(IServiceProvider services, string? name)
    {
        var clock = services.GetRequiredService<IClock>();
        var prefs = await services.GetRequiredService<IPreferencesService>().GetAsync();
        var shared = prefs.SharedHabitIds.ToHashSet();
        var overview = await services.GetRequiredService<IHabitService>().GetOverviewAsync(clock.Today);
        return new SharedProfile(
            string.IsNullOrWhiteSpace(name) ? "A friend" : name,
            clock.Today,
            overview.Where(o => shared.Contains(o.Habit.Id)).ToList());
    }
}
