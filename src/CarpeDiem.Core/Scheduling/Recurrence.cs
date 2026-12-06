using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CarpeDiem.Core.Scheduling;

public enum Frequency
{
    Daily,
    Weekly,
    Monthly,
    Yearly,
}

/// <summary>
/// A repeating rule shared by habits and recurring tasks, e.g. "every day", "every 2 weeks",
/// "every Mon, Wed, Thu" or "every month on the 15th".
/// </summary>
/// <param name="Frequency">The base unit.</param>
/// <param name="Interval">Repeat every N units (≥ 1).</param>
/// <param name="Days">For weekly rules: the specific days of the week. <see cref="Weekdays.None"/> means "any day".</param>
/// <param name="DayOfMonth">For monthly rules: the preferred day of the month (0 = keep the current day).</param>
/// <param name="FromCompletion">For tasks: the next due date is counted from the completion date (Todoist's "every!").</param>
[JsonConverter(typeof(RecurrenceJsonConverter))]
public sealed record Recurrence(
    Frequency Frequency,
    int Interval = 1,
    Weekdays Days = Weekdays.None,
    int DayOfMonth = 0,
    bool FromCompletion = false)
{
    public static Recurrence Daily { get; } = new(Frequency.Daily);
    public static Recurrence Weekly { get; } = new(Frequency.Weekly);
    public static Recurrence Monthly { get; } = new(Frequency.Monthly);
    public static Recurrence Yearly { get; } = new(Frequency.Yearly);

    public static Recurrence OnDays(Weekdays days) => new(Frequency.Weekly, 1, days);

    /// <summary>True when the rule targets specific weekdays rather than whole periods.</summary>
    public bool HasSpecificDays => Frequency == Frequency.Weekly && (Days & Weekdays.All) != Weekdays.None;

    /// <summary>Returns a copy with invalid values corrected (interval ≥ 1, days only on weekly rules, etc.).</summary>
    public Recurrence Normalize() => this with
    {
        Interval = Math.Clamp(Interval, 1, 365),
        Days = Frequency == Frequency.Weekly ? Days & Weekdays.All : Weekdays.None,
        DayOfMonth = Frequency == Frequency.Monthly ? Math.Clamp(DayOfMonth, 0, 31) : 0,
    };

    /// <summary>The first date the rule is "on" at or after <paramref name="date"/>.</summary>
    public DateOnly FirstOnOrAfter(DateOnly date)
    {
        if (HasSpecificDays)
        {
            for (var i = 0; i < 7; i++)
            {
                var candidate = date.AddDays(i);
                if (Days.Contains(candidate.DayOfWeek))
                {
                    return candidate;
                }
            }
        }

        if (Frequency == Frequency.Monthly && DayOfMonth > 0)
        {
            var thisMonth = date.AddMonthsPinned(0, DayOfMonth);
            return thisMonth >= date ? thisMonth : date.AddMonthsPinned(1, DayOfMonth);
        }

        return date;
    }

    /// <summary>The next occurrence strictly after <paramref name="from"/>.</summary>
    public DateOnly NextAfter(DateOnly from)
    {
        var interval = Math.Max(1, Interval);
        switch (Frequency)
        {
            case Frequency.Daily:
                return from.AddDays(interval);

            case Frequency.Weekly when HasSpecificDays:
                var originWeek = from.StartOfWeek();
                for (var i = 1; i <= 7 * interval + 7; i++)
                {
                    var candidate = from.AddDays(i);
                    var weeksApart = (candidate.StartOfWeek().DayNumber - originWeek.DayNumber) / 7;
                    if (Days.Contains(candidate.DayOfWeek) && weeksApart % interval == 0)
                    {
                        return candidate;
                    }
                }

                return from.AddDays(7 * interval); // unreachable with a valid day set

            case Frequency.Weekly:
                return from.AddDays(7 * interval);

            case Frequency.Monthly:
                return from.AddMonthsPinned(interval, DayOfMonth > 0 ? DayOfMonth : from.Day);

            case Frequency.Yearly:
                return from.AddYears(interval);

            default:
                throw new ArgumentOutOfRangeException(nameof(Frequency), Frequency, null);
        }
    }

    /// <summary>Human readable description, e.g. "Every 2 weeks" or "Every Mon, Wed".</summary>
    public string Describe()
    {
        var bang = FromCompletion ? " after completion" : string.Empty;
        if (HasSpecificDays)
        {
            var days = Days.ToShortString();
            var prefix = Interval > 1 ? $"Every {Interval} weeks on" : "Every";
            return Days == Weekdays.All && Interval == 1 ? "Every day" + bang : $"{prefix} {days}{bang}";
        }

        var unit = Frequency switch
        {
            Frequency.Daily => "day",
            Frequency.Weekly => "week",
            Frequency.Monthly => "month",
            _ => "year",
        };

        var text = Interval == 1 ? $"Every {unit}" : Interval == 2 ? $"Every other {unit}" : $"Every {Interval} {unit}s";
        if (Frequency == Frequency.Monthly && DayOfMonth > 0)
        {
            text += $" on the {Ordinal(DayOfMonth)}";
        }

        return text + bang;
    }

    /// <summary>Compact, stable storage format: <c>D1</c>, <c>W2:Mon,Thu</c>, <c>M1@15</c>, <c>Y1</c>; a trailing <c>!</c> marks FromCompletion.</summary>
    public override string ToString()
    {
        var sb = new StringBuilder();
        sb.Append(Frequency switch
        {
            Frequency.Daily => 'D',
            Frequency.Weekly => 'W',
            Frequency.Monthly => 'M',
            _ => 'Y',
        });
        sb.Append(Interval.ToString(CultureInfo.InvariantCulture));
        if (HasSpecificDays)
        {
            sb.Append(':').Append(string.Join(',', Days.Days().Select(d => d.ShortName())));
        }

        if (Frequency == Frequency.Monthly && DayOfMonth > 0)
        {
            sb.Append('@').Append(DayOfMonth.ToString(CultureInfo.InvariantCulture));
        }

        if (FromCompletion)
        {
            sb.Append('!');
        }

        return sb.ToString();
    }

    public static Recurrence Parse(string value) =>
        TryParse(value, out var result) ? result : throw new FormatException($"Invalid recurrence '{value}'.");

    public static bool TryParse(string? value, out Recurrence result)
    {
        result = Daily;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var s = value.Trim();
        var fromCompletion = s.EndsWith('!');
        if (fromCompletion)
        {
            s = s[..^1];
        }

        Frequency frequency;
        switch (char.ToUpperInvariant(s[0]))
        {
            case 'D': frequency = Frequency.Daily; break;
            case 'W': frequency = Frequency.Weekly; break;
            case 'M': frequency = Frequency.Monthly; break;
            case 'Y': frequency = Frequency.Yearly; break;
            default: return false;
        }

        var rest = s[1..];
        var days = Weekdays.None;
        var dayOfMonth = 0;

        var colon = rest.IndexOf(':');
        if (colon >= 0)
        {
            foreach (var name in rest[(colon + 1)..].Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var match = Enum.GetValues<DayOfWeek>().FirstOrDefault(d => d.ShortName().Equals(name.Trim(), StringComparison.OrdinalIgnoreCase), (DayOfWeek)(-1));
                if ((int)match < 0)
                {
                    return false;
                }

                days |= match.ToFlag();
            }

            rest = rest[..colon];
        }

        var at = rest.IndexOf('@');
        if (at >= 0)
        {
            if (!int.TryParse(rest[(at + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out dayOfMonth))
            {
                return false;
            }

            rest = rest[..at];
        }

        if (!int.TryParse(rest, NumberStyles.None, CultureInfo.InvariantCulture, out var interval) || interval < 1)
        {
            return false;
        }

        result = new Recurrence(frequency, interval, days, dayOfMonth, fromCompletion).Normalize();
        return true;
    }

    internal static string Ordinal(int n)
    {
        var suffix = (n % 100) is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
        return n.ToString(CultureInfo.InvariantCulture) + suffix;
    }
}

internal sealed class RecurrenceJsonConverter : JsonConverter<Recurrence>
{
    public override Recurrence? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.Null ? null : Recurrence.Parse(reader.GetString()!);

    public override void Write(Utf8JsonWriter writer, Recurrence value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}
