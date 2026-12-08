using System.Globalization;
using CarpeDiem.Core.Models;

namespace CarpeDiem.Core.Rules;

/// <summary>
/// Units a habit can be measured in. Amounts are stored as integers: a unit with <see cref="Unit.Scale"/> 1000
/// (litres, kilometres) stores thousandths, so "1.5 L" is stored as 1500.
/// </summary>
public static class HabitUnits
{
    /// <param name="Key">Stored on the habit; null means plain check-ins.</param>
    /// <param name="Label">Shown after amounts ("2 L", "8,000 steps").</param>
    /// <param name="Scale">Stored units per displayed unit.</param>
    /// <param name="DefaultStep">What + adds by default, in stored units.</param>
    /// <param name="DefaultGoal">Suggested daily goal, in stored units.</param>
    public sealed record Unit(string? Key, string Label, string Name, int Scale, int DefaultStep, int DefaultGoal);

    public static readonly Unit Times = new(null, "times", "Check-ins (times)", 1, 1, 1);

    public static readonly Unit[] All =
    [
        Times,
        new("L", "L", "Litres (water)", 1000, 250, 2000),
        new("glasses", "glasses", "Glasses", 1, 1, 8),
        new("steps", "steps", "Steps", 1, 1000, 10000),
        new("km", "km", "Kilometres", 1000, 500, 5000),
        new("min", "min", "Minutes (study, screen time…)", 1, 5, 30),
        new("h", "h", "Hours", 60, 15, 60),
        new("pages", "pages", "Pages", 1, 5, 20),
        new("kcal", "cal", "Calories", 1, 100, 2000),
        new("g", "g", "Grams (protein…)", 1, 10, 120),
        new("reps", "reps", "Reps", 1, 10, 100),
        new("words", "words", "Words", 1, 100, 500),
    ];

    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-CA");

    /// <summary>The unit for a habit's stored key. Unknown keys are custom units counted in whole numbers.</summary>
    public static Unit Of(string? key) =>
        string.IsNullOrWhiteSpace(key) ? Times : All.FirstOrDefault(u => u.Key == key) ?? new Unit(key, key, key, 1, 1, 1);

    public static Unit Of(Habit habit) => Of(habit.Unit);

    /// <summary>"1500" in L → "1.5 L"; "8000" in steps → "8,000 steps"; "3" times → "3×".</summary>
    public static string Format(int stored, Unit unit, bool withLabel = true)
    {
        var number = Number(stored, unit);
        return !withLabel ? number : unit.Key is null ? $"{number}×" : $"{number} {unit.Label}";
    }

    public static string Number(int stored, Unit unit)
    {
        var value = (decimal)stored / unit.Scale;
        return value.ToString(value == decimal.Truncate(value) ? "#,0" : "#,0.##", Culture);
    }

    /// <summary>Parses what someone typed ("1.5", "1,5", "8000") into stored units, or null if it isn't a number.</summary>
    public static int? Parse(string? text, Unit unit)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var cleaned = text.Trim().Replace(" ", string.Empty).Replace(' '.ToString(), string.Empty);
        if (cleaned.Count(c => c == ',') == 1 && !cleaned.Contains('.') && cleaned.Length - cleaned.IndexOf(',') - 1 != 3)
        {
            cleaned = cleaned.Replace(',', '.'); // "1,5" in French means 1.5
        }

        cleaned = cleaned.Replace(",", string.Empty);
        return decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) && value >= 0
            ? (int)Math.Min(decimal.Round(value * unit.Scale), HabitRules.MaxCheckInsPerDay)
            : null;
    }

    /// <summary>What one tap (or one Siri check-in) adds: 1 check-in, or one step of the unit.</summary>
    public static int TapAmount(Habit habit) => habit.Unit is null ? 1 : Math.Max(1, habit.Step);

    /// <summary>What an automatic check-in adds: one check-in, or the whole goal for measured habits.</summary>
    public static int DoneAmount(Habit habit) => habit.Unit is null ? 1 : Math.Max(1, habit.TimesPerPeriod);

    /// <summary>The icon as plain text for notifications: emoji as is, nothing for line icons.</summary>
    public static string TextIcon(string? icon) => string.IsNullOrWhiteSpace(icon) || icon.StartsWith("i:", StringComparison.Ordinal) ? string.Empty : icon + " ";

    /// <summary>True when the habit is done in one tap (a check button) rather than in steps (a + button).</summary>
    public static bool IsSingleStep(Habit habit) => habit.TimesPerPeriod <= Math.Max(1, habit.Step);

    /// <summary>"2 L per day", "60 min every Mon, Wed", "3× per week", "Every day".</summary>
    public static string Describe(Habit habit)
    {
        var unit = Of(habit);
        if (unit.Key is null)
        {
            return habit.Schedule.Describe();
        }

        var goal = Format(habit.TimesPerPeriod, unit);
        var recurrence = habit.Recurrence;
        if (recurrence.HasSpecificDays)
        {
            return $"{goal} · {recurrence.Describe()}";
        }

        var period = recurrence.Frequency switch
        {
            Scheduling.Frequency.Daily => "day",
            Scheduling.Frequency.Weekly => "week",
            Scheduling.Frequency.Monthly => "month",
            _ => "year",
        };

        return recurrence.Interval == 1 ? $"{goal} per {period}" : $"{goal} every {recurrence.Interval} {period}s";
    }
}
