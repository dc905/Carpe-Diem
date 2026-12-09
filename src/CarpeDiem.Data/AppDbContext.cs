using CarpeDiem.Core.Models;
using CarpeDiem.Core.Rules;
using CarpeDiem.Core.Scheduling;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace CarpeDiem.Data;

/// <summary>
/// Accounts (ASP.NET Core Identity tables) plus every user's habits and tasks.
/// Works with PostgreSQL (e.g. Supabase) in production and SQLite for local development and tests.
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser>(options), IDataProtectionKeyContext
{
    /// <summary>Keys that encrypt sign-in cookies, stored here so restarts and redeploys don't sign everyone out.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    public DbSet<Habit> Habits => Set<Habit>();

    public DbSet<HabitEntry> HabitEntries => Set<HabitEntry>();

    public DbSet<TodoTask> Tasks => Set<TodoTask>();

    public DbSet<Project> Projects => Set<Project>();

    public DbSet<TaskCompletion> TaskCompletions => Set<TaskCompletion>();

    public DbSet<DailyEntry> DailyEntries => Set<DailyEntry>();

    public DbSet<FocusSession> FocusSessions => Set<FocusSession>();

    public DbSet<UserPreferences> Preferences => Set<UserPreferences>();

    public DbSet<ApiToken> ApiTokens => Set<ApiToken>();

    public DbSet<Friend> Friends => Set<Friend>();

    public DbSet<IntegrationKey> IntegrationKeys => Set<IntegrationKey>();

    public DbSet<PushSubscription> PushSubscriptions => Set<PushSubscription>();

    public DbSet<WeeklyReview> WeeklyReviews => Set<WeeklyReview>();

    public DbSet<SentNotification> SentNotifications => Set<SentNotification>();

    public DbSet<AppSecret> AppSecrets => Set<AppSecret>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        var recurrence = new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<Recurrence, string>(
            r => r.ToString(),
            s => Recurrence.Parse(s));

        builder.Entity<AppUser>(user =>
        {
            user.Property(u => u.DisplayName).HasMaxLength(80);
            user.Property(u => u.TimeZone).HasMaxLength(64);
        });

        builder.Entity<Habit>(habit =>
        {
            habit.ToTable("habits");
            habit.HasKey(h => h.Id);
            habit.Property(h => h.UserId).IsRequired();
            habit.Property(h => h.Name).HasMaxLength(HabitRules.MaxName).IsRequired();
            habit.Property(h => h.Description).HasMaxLength(HabitRules.MaxDescription);
            habit.Property(h => h.Icon).HasMaxLength(HabitRules.MaxIcon);
            habit.Property(h => h.AutoCheckIn).HasMaxLength(100);
            habit.Property(h => h.Group).HasMaxLength(HabitRules.MaxGroup);
            habit.HasIndex(h => new { h.UserId, h.EndDate });
            habit.Property(h => h.Unit).HasMaxLength(HabitRules.MaxUnit);
            habit.Property(h => h.Step).HasDefaultValue(1);
            habit.Property(h => h.Color).HasMaxLength(16);
            habit.Property(h => h.Recurrence).HasConversion(recurrence).HasMaxLength(64);
            habit.HasIndex(h => new { h.UserId, h.IsArchived, h.Order });
            habit.HasOne<AppUser>().WithMany().HasForeignKey(h => h.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<HabitEntry>(entry =>
        {
            entry.ToTable("habit_entries");
            entry.HasKey(e => new { e.HabitId, e.Date });
            entry.Property(e => e.UserId).IsRequired();
            entry.HasIndex(e => new { e.UserId, e.Date });   // "all my check-ins since X" in one indexed query
            entry.HasOne<Habit>().WithMany().HasForeignKey(e => e.HabitId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Project>(project =>
        {
            project.ToTable("projects");
            project.HasKey(p => p.Id);
            project.Property(p => p.UserId).IsRequired();
            project.Property(p => p.Name).HasMaxLength(120).IsRequired();
            project.Property(p => p.Color).HasMaxLength(16);
            project.HasIndex(p => new { p.UserId, p.Order });
            project.HasOne<AppUser>().WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        var labels = new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<List<string>, string>(
            list => string.Join('\n', list),
            text => text.Length == 0 ? new List<string>() : text.Split('\n', StringSplitOptions.None).ToList());
        var labelsComparer = new ValueComparer<List<string>>(
            (a, b) => (a ?? new List<string>()).SequenceEqual(b ?? new List<string>()),
            list => list.Aggregate(0, (hash, label) => HashCode.Combine(hash, label.GetHashCode())),
            list => list.ToList());

        builder.Entity<TodoTask>(task =>
        {
            task.ToTable("tasks");
            task.HasKey(t => t.Id);
            task.Property(t => t.UserId).IsRequired();
            task.Property(t => t.Title).HasMaxLength(500).IsRequired();
            task.Property(t => t.Description).HasMaxLength(5000);
            task.Property(t => t.Recurrence).HasConversion(recurrence!).HasMaxLength(64);
            task.Property(t => t.Labels).HasConversion(labels, labelsComparer).HasMaxLength(1000);
            task.HasIndex(t => new { t.UserId, t.IsCompleted, t.DueDate });
            task.HasIndex(t => new { t.UserId, t.ProjectId });
            task.HasIndex(t => t.ParentId);
            task.HasOne<AppUser>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
            task.HasOne<Project>().WithMany().HasForeignKey(t => t.ProjectId).OnDelete(DeleteBehavior.SetNull);
            task.HasOne<TodoTask>().WithMany().HasForeignKey(t => t.ParentId).OnDelete(DeleteBehavior.Cascade);
        });

        var guidList = new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<List<Guid>, string>(
            list => string.Join(',', list),
            text => text.Length == 0 ? new List<Guid>() : text.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Guid.Parse).ToList());
        var guidListComparer = new ValueComparer<List<Guid>>(
            (a, b) => (a ?? new List<Guid>()).SequenceEqual(b ?? new List<Guid>()),
            list => list.Aggregate(0, (hash, id) => HashCode.Combine(hash, id.GetHashCode())),
            list => list.ToList());

        builder.Entity<DailyEntry>(entry =>
        {
            entry.ToTable("daily_entries");
            entry.HasKey(e => new { e.UserId, e.Date });
            entry.Property(e => e.Note).HasMaxLength(2000);
            entry.HasOne<AppUser>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<FocusSession>(session =>
        {
            session.ToTable("focus_sessions");
            session.HasKey(s => s.Id);
            session.Property(s => s.UserId).IsRequired();
            session.Property(s => s.Label).HasMaxLength(120);
            session.Ignore(s => s.PlannedEnd);
            session.HasIndex(s => new { s.UserId, s.StartedAt });
            session.HasOne<AppUser>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<UserPreferences>(prefs =>
        {
            prefs.ToTable("user_preferences");
            prefs.HasKey(p => p.UserId);
            prefs.Property(p => p.FocusStartShortcut).HasMaxLength(100);
            prefs.Property(p => p.FocusEndShortcut).HasMaxLength(100);
            prefs.Property(p => p.BlockedSites).HasConversion(labels, labelsComparer).HasMaxLength(4000);
            prefs.Property(p => p.UnlockHabitIds).HasConversion(guidList, guidListComparer).HasMaxLength(4000);
            prefs.Property(p => p.SharedHabitIds).HasConversion(guidList, guidListComparer).HasMaxLength(4000);
            prefs.Property(p => p.CalendarFeedToken).HasMaxLength(64);
            prefs.Property(p => p.ShareToken).HasMaxLength(64);
            prefs.Property(p => p.ExternalCalendarUrl).HasMaxLength(2000);
            prefs.Property(p => p.Calendars).HasConversion(
                v => System.Text.Json.JsonSerializer.Serialize(v, (System.Text.Json.JsonSerializerOptions?)null),
                v => string.IsNullOrEmpty(v) ? new List<CalendarLink>() : System.Text.Json.JsonSerializer.Deserialize<List<CalendarLink>>(v, (System.Text.Json.JsonSerializerOptions?)null) ?? new List<CalendarLink>(),
                new ValueComparer<List<CalendarLink>>(
                    (a, b) => a!.SequenceEqual(b!),
                    v => v.Aggregate(0, (h, c) => HashCode.Combine(h, c.GetHashCode())),
                    v => v.ToList()))
                .HasMaxLength(20000);
            prefs.HasIndex(p => p.CalendarFeedToken).IsUnique();
            prefs.HasIndex(p => p.ShareToken).IsUnique();
            prefs.HasOne<AppUser>().WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<IntegrationKey>(key =>
        {
            key.ToTable("integration_keys");
            key.HasKey(k => new { k.UserId, k.Provider });
            key.Property(k => k.Provider).HasMaxLength(32);
            key.Property(k => k.Secret).HasMaxLength(4000).IsRequired();
            key.HasOne<AppUser>().WithMany().HasForeignKey(k => k.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Friend>(friend =>
        {
            friend.ToTable("friends");
            friend.HasKey(f => f.Id);
            friend.Property(f => f.UserId).IsRequired();
            friend.Property(f => f.ShareToken).HasMaxLength(64).IsRequired();
            friend.Property(f => f.Nickname).HasMaxLength(60);
            friend.HasIndex(f => new { f.UserId, f.ShareToken }).IsUnique();
            friend.HasOne<AppUser>().WithMany().HasForeignKey(f => f.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ApiToken>(token =>
        {
            token.ToTable("api_tokens");
            token.HasKey(t => t.Id);
            token.Property(t => t.UserId).IsRequired();
            token.Property(t => t.Name).HasMaxLength(80);
            token.Property(t => t.Prefix).HasMaxLength(16);
            token.Property(t => t.TokenHash).HasMaxLength(64).IsRequired();
            token.HasIndex(t => t.TokenHash).IsUnique();
            token.HasOne<AppUser>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<PushSubscription>(push =>
        {
            push.ToTable("push_subscriptions");
            push.HasKey(p => p.Id);
            push.Property(p => p.UserId).IsRequired();
            push.Property(p => p.Endpoint).HasMaxLength(1000).IsRequired();
            push.Property(p => p.P256dh).HasMaxLength(200);
            push.Property(p => p.Auth).HasMaxLength(100);
            push.Property(p => p.Device).HasMaxLength(200);
            push.HasIndex(p => p.Endpoint).IsUnique();
            push.HasIndex(p => p.UserId);
            push.HasOne<AppUser>().WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<WeeklyReview>(review =>
        {
            review.ToTable("weekly_reviews");
            review.HasKey(r => new { r.UserId, r.WeekStart });
            review.Property(r => r.Text).HasMaxLength(8000);
            review.HasOne<AppUser>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<SentNotification>(sent =>
        {
            sent.ToTable("sent_notifications");
            sent.HasKey(n => new { n.UserId, n.Key });
            sent.Property(n => n.Key).HasMaxLength(120);
            sent.HasIndex(n => n.SentAt);
            sent.HasOne<AppUser>().WithMany().HasForeignKey(n => n.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<AppSecret>(secret =>
        {
            secret.ToTable("app_secrets");
            secret.HasKey(s => s.Name);
            secret.Property(s => s.Name).HasMaxLength(64);
            secret.Property(s => s.Value).HasMaxLength(4000);
        });

        builder.Entity<TaskCompletion>(completion =>
        {
            completion.ToTable("task_completions");
            completion.HasKey(c => c.Id);
            completion.Property(c => c.UserId).IsRequired();
            completion.Property(c => c.Title).HasMaxLength(500);
            completion.HasIndex(c => new { c.UserId, c.CompletedAt });
            completion.HasOne<AppUser>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
