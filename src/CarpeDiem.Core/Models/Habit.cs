using System.Text.Json.Serialization;
using CarpeDiem.Core.Scheduling;

namespace CarpeDiem.Core.Models;

public sealed class Habit
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>An emoji shown next to the habit.</summary>
    public string Icon { get; set; } = "✨";

    /// <summary>Accent colour as a CSS hex value.</summary>
    public string Color { get; set; } = "#e2673a";

    public Recurrence Recurrence { get; set; } = Recurrence.Daily;

    /// <summary>Check-ins needed to complete one period (e.g. 3 for "3× per week", 8 for "8 glasses a day").</summary>
    public int TimesPerPeriod { get; set; } = 1;

    public DateOnly StartDate { get; set; }

    public bool IsArchived { get; set; }

    public int Order { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Cached streak numbers, refreshed whenever a check-in changes.</summary>
    public HabitStats Stats { get; set; } = new();

    [JsonIgnore]
    public HabitSchedule Schedule => new(Recurrence, StartDate, TimesPerPeriod);

    public Habit Clone()
    {
        var copy = (Habit)MemberwiseClone();
        copy.Stats = Stats with { };
        return copy;
    }
}

/// <summary>Streak numbers cached on the habit so lists render without touching history.</summary>
public sealed record HabitStats
{
    public int CurrentStreak { get; init; }

    public int BestStreak { get; init; }

    public long? LastCompletedPeriod { get; init; }

    public int CompletedPeriods { get; init; }

    public int TotalCheckIns { get; init; }

    public static HabitStats From(StreakSummary summary) => new()
    {
        CurrentStreak = summary.Current,
        BestStreak = summary.Best,
        LastCompletedPeriod = summary.LastCompletedPeriod,
        CompletedPeriods = summary.CompletedPeriods,
        TotalCheckIns = summary.TotalCheckIns,
    };
}

/// <summary>Number of check-ins for one habit on one day.</summary>
public sealed record HabitEntry(Guid HabitId, DateOnly Date, int Count);
