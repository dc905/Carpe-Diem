using System.Text.Json.Serialization;
using CarpeDiem.Core.Scheduling;

namespace CarpeDiem.Core.Models;

public sealed class Habit
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Owner of the habit.</summary>
    public string UserId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>An emoji, or <c>i:name</c> for one of the app's line icons.</summary>
    public string Icon { get; set; } = "✨";

    /// <summary>Accent colour as a CSS hex value.</summary>
    public string Color { get; set; } = "#e2673a";

    public Recurrence Recurrence { get; set; } = Recurrence.Daily;

    /// <summary>Check-ins needed to complete one period (e.g. 3 for "3× per week", 8 for "8 glasses a day").</summary>
    public int TimesPerPeriod { get; set; } = 1;

    public DateOnly StartDate { get; set; }

    /// <summary>Send a reminder at this time on scheduled days if the habit isn't done yet.</summary>
    public TimeOnly? ReminderTime { get; set; }

    /// <summary>
    /// Checks the habit in automatically from another service, e.g. <c>github:dc905</c> (a push to GitHub that day).
    /// See <see cref="Rules.AutoCheckIn"/>.
    /// </summary>
    public string? AutoCheckIn { get; set; }

    /// <summary>
    /// Last day of a temporary habit ("study every day until exams end"). After it the habit is finished:
    /// it's no longer due, keeps its final streak, and is listed under Finished.
    /// </summary>
    public DateOnly? EndDate { get; set; }

    /// <summary>True once a temporary habit's last day has passed.</summary>
    public bool IsFinished(DateOnly today) => EndDate is { } end && today > end;

    /// <summary>Optional group the habit is listed under, e.g. "Morning" or "Health".</summary>
    public string? Group { get; set; }

    /// <summary>
    /// What the habit is measured in (see <see cref="Rules.HabitUnits"/>): null for plain check-ins,
    /// or e.g. "L", "steps", "min". Amounts are stored as whole numbers of the unit's smallest step
    /// (millilitres for L), and <see cref="TimesPerPeriod"/> is then the goal.
    /// </summary>
    public string? Unit { get; set; }

    /// <summary>How much one tap on + adds, in stored units (e.g. 250 for 250 mL).</summary>
    public int Step { get; set; } = 1;

    public bool IsArchived { get; set; }

    public int Order { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Cached streak numbers, refreshed whenever a check-in changes, so lists never need history.
    public int CurrentStreak { get; set; }

    public int BestStreak { get; set; }

    public long? LastCompletedPeriod { get; set; }

    public int CompletedPeriods { get; set; }

    public int TotalCheckIns { get; set; }

    [JsonIgnore]
    public HabitSchedule Schedule => new(Recurrence, StartDate, TimesPerPeriod, EndDate);

    /// <summary>Applies freshly computed streak numbers to the cached fields.</summary>
    public void ApplyStats(StreakSummary summary)
    {
        CurrentStreak = summary.Current;
        BestStreak = summary.Best;
        LastCompletedPeriod = summary.LastCompletedPeriod;
        CompletedPeriods = summary.CompletedPeriods;
        TotalCheckIns = summary.TotalCheckIns;
    }

    /// <summary>Current streak adjusted for periods missed since it was cached.</summary>
    public int EffectiveStreak(DateOnly today) =>
        StreakCalculator.EffectiveStreak(Schedule, CurrentStreak, LastCompletedPeriod, today);

    public Habit Clone() => (Habit)MemberwiseClone();
}

/// <summary>Number of check-ins for one habit on one day.</summary>
public sealed class HabitEntry
{
    public Guid HabitId { get; set; }

    /// <summary>Owner, stored alongside the entry so a user's check-ins can be read with one indexed query.</summary>
    public string UserId { get; set; } = string.Empty;

    public DateOnly Date { get; set; }

    public int Count { get; set; }

    /// <summary>The day was skipped on purpose (sick, travelling…): it excuses the period instead of breaking the streak.</summary>
    public bool Skipped { get; set; }
}
