using CarpeDiem.Core.Models;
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
            habit.Property(h => h.Name).HasMaxLength(200).IsRequired();
            habit.Property(h => h.Description).HasMaxLength(2000);
            habit.Property(h => h.Icon).HasMaxLength(16);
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
