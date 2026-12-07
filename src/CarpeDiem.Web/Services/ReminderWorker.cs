using CarpeDiem.Core.Abstractions;
using CarpeDiem.Core.Rules;
using CarpeDiem.Data;

namespace CarpeDiem.Web.Services;

/// <summary>
/// Once a minute: for everyone who turned notifications on, work out which reminders are due
/// (<see cref="ReminderPlanner"/>) and send each one once.
/// </summary>
public sealed class ReminderWorker(
    IServiceScopeFactory scopes,
    AccountLookup lookup,
    PushSender push,
    ILogger<ReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        var lastPrune = DateTime.MinValue;

        do
        {
            try
            {
                await RunOnceAsync(stoppingToken);
                if (DateTime.UtcNow - lastPrune > TimeSpan.FromHours(6))
                {
                    await lookup.PruneSentAsync(TimeSpan.FromDays(3));
                    lastPrune = DateTime.UtcNow;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Reminder run failed; trying again next minute.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        foreach (var account in await lookup.UsersWithPushAsync())
        {
            var reminders = await UserContextOverride.RunAsAsync(scopes, account, async services =>
            {
                var clock = services.GetRequiredService<IClock>();
                var today = clock.Today;
                var habits = await services.GetRequiredService<IHabitService>().GetOverviewAsync(today);
                var tasks = await services.GetRequiredService<ITaskService>().QueryAsync(new TaskQuery { DueFrom = today.AddDays(-30), DueTo = today });
                var prefs = await services.GetRequiredService<IPreferencesService>().GetAsync();
                var entry = await services.GetRequiredService<IJournalService>().GetAsync(today);
                var focus = services.GetRequiredService<IFocusService>();
                await focus.GetActiveAsync(); // finishes sessions whose time ran out
                var ended = (await focus.GetSinceAsync(clock.UtcNow.AddHours(-12)))
                    .FirstOrDefault(s => s.Completed && s.EndedAt is { } end && clock.UtcNow - end < ReminderPlanner.GraceWindow);

                return ReminderPlanner.Plan(clock.Now, habits, tasks, prefs, entry, ended);
            });

            foreach (var reminder in reminders)
            {
                if (await lookup.TryMarkSentAsync(account.UserId, reminder.Key))
                {
                    await push.SendToUserAsync(account.UserId, reminder.Message, cancellationToken);
                }
            }
        }
    }
}
