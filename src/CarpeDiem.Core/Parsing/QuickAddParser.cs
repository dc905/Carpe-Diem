using System.Globalization;
using System.Text.RegularExpressions;
using CarpeDiem.Core.Models;
using CarpeDiem.Core.Scheduling;

namespace CarpeDiem.Core.Parsing;

/// <summary>The result of parsing a quick-add line for a task.</summary>
public sealed record TaskDraft(
    string Title,
    Priority? Priority,
    string? Project,
    IReadOnlyList<string> Labels,
    DateOnly? DueDate,
    TimeOnly? DueTime,
    Recurrence? Recurrence);

/// <summary>The result of parsing a quick-add line for a habit.</summary>
public sealed record HabitDraft(string Name, Recurrence Recurrence, int TimesPerPeriod);

/// <summary>
/// Natural-language quick add, e.g. <c>Submit COMP 346 lab tomorrow at 5pm p1 #school @urgent</c>
/// or <c>Gym every mon wed thu</c>. Words in "double quotes" are never interpreted.
/// </summary>
public static partial class QuickAddParser
{
    private readonly record struct Token(string Text, bool Literal)
    {
        public string Word => Text.TrimEnd(',', '.').ToLowerInvariant();
    }

    private static readonly string[] MonthNames =
        ["jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec"];

    public static TaskDraft ParseTask(string input, DateOnly today)
    {
        var tokens = Tokenize(input);
        var title = new List<string>();
        var labels = new List<string>();
        Priority? priority = null;
        string? project = null;
        DateOnly? date = null;
        TimeOnly? time = null;
        Recurrence? recurrence = null;

        for (var i = 0; i < tokens.Count;)
        {
            var token = tokens[i];
            if (token.Literal)
            {
                title.Add(token.Text);
                i++;
                continue;
            }

            var word = token.Word;
            int used;

            if (PriorityRegex().Match(word) is { Success: true } p)
            {
                priority = (Priority)int.Parse(p.Groups[1].Value, CultureInfo.InvariantCulture);
                used = 1;
            }
            else if (token.Text.Length > 1 && token.Text[0] == '#')
            {
                project = token.Text[1..].TrimEnd(',', '.');
                used = 1;
            }
            else if (token.Text.Length > 1 && token.Text[0] == '@')
            {
                var label = token.Text[1..].TrimEnd(',', '.');
                if (!labels.Contains(label, StringComparer.OrdinalIgnoreCase))
                {
                    labels.Add(label);
                }

                used = 1;
            }
            else if (recurrence is null && TryRecurrence(tokens, i, out var rule, out used))
            {
                recurrence = rule;
            }
            else if (date is null && TryDate(tokens, i, today, out var d, out used))
            {
                date = d;
            }
            else if (time is null && TryTime(tokens, i, out var t, out used))
            {
                time = t;
            }
            else
            {
                title.Add(token.Text);
                used = 1;
            }

            i += used;
        }

        if (recurrence is not null)
        {
            date ??= recurrence.FirstOnOrAfter(today);
            if (recurrence is { Frequency: Frequency.Monthly, DayOfMonth: 0 })
            {
                recurrence = recurrence with { DayOfMonth = date.Value.Day };
            }
        }

        if (time is not null)
        {
            date ??= today;
        }

        var text = string.Join(' ', title).Trim();
        return new TaskDraft(text.Length > 0 ? text : input.Trim(), priority, project, labels, date, time, recurrence);
    }

    public static HabitDraft ParseHabit(string input)
    {
        var tokens = Tokenize(input);
        var name = new List<string>();
        Recurrence? recurrence = null;
        Frequency? countUnit = null;
        var times = 1;

        for (var i = 0; i < tokens.Count;)
        {
            var token = tokens[i];
            int used;

            if (token.Literal)
            {
                name.Add(token.Text);
                used = 1;
            }
            else if (TryTimesPer(tokens, i, out var count, out var unit, out used))
            {
                times = count;
                countUnit = unit ?? countUnit;
            }
            else if (recurrence is null && TryRecurrence(tokens, i, out var rule, out used))
            {
                recurrence = rule with { FromCompletion = false };
            }
            else
            {
                name.Add(token.Text);
                used = 1;
            }

            i += used;
        }

        recurrence ??= countUnit switch
        {
            Frequency.Weekly => Recurrence.Weekly,
            Frequency.Monthly => Recurrence.Monthly,
            Frequency.Yearly => Recurrence.Yearly,
            _ => Recurrence.Daily,
        };

        if (recurrence.HasSpecificDays)
        {
            times = 1; // each scheduled day is its own period
        }

        var text = string.Join(' ', name).Trim();
        return new HabitDraft(text.Length > 0 ? text : input.Trim(), recurrence, Math.Clamp(times, 1, 100));
    }

    // ---------------------------------------------------------------- tokens

    private static List<Token> Tokenize(string input)
    {
        var tokens = new List<Token>();
        var quoted = false;
        var start = 0;

        for (var i = 0; i <= input.Length; i++)
        {
            var atEnd = i == input.Length;
            var c = atEnd ? ' ' : input[i];

            if (c == '"')
            {
                Flush(i);
                quoted = !quoted;
                start = i + 1;
            }
            else if (!quoted && char.IsWhiteSpace(c) || atEnd)
            {
                Flush(i);
                start = i + 1;
            }

            void Flush(int end)
            {
                if (end > start)
                {
                    tokens.Add(new Token(input[start..end], quoted));
                }
            }
        }

        return tokens;
    }

    private static string WordAt(List<Token> tokens, int index) =>
        index < tokens.Count && !tokens[index].Literal ? tokens[index].Word : string.Empty;

    // ------------------------------------------------------------ recurrence

    private static bool TryRecurrence(List<Token> tokens, int i, out Recurrence rule, out int used)
    {
        rule = Recurrence.Daily;
        used = 0;
        var first = WordAt(tokens, i);

        switch (first)
        {
            case "daily": rule = Recurrence.Daily; used = 1; return true;
            case "weekly": rule = Recurrence.Weekly; used = 1; return true;
            case "monthly": rule = Recurrence.Monthly; used = 1; return true;
            case "yearly" or "annually": rule = Recurrence.Yearly; used = 1; return true;
        }

        if (first is not ("every" or "every!" or "ev" or "ev!"))
        {
            return false;
        }

        var fromCompletion = first.EndsWith('!');
        var j = i + 1;
        var interval = 1;

        if (int.TryParse(WordAt(tokens, j), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0)
        {
            interval = n;
            j++;
        }
        else if (WordAt(tokens, j) == "other")
        {
            interval = 2;
            j++;
        }

        var word = WordAt(tokens, j);
        Recurrence? result = word switch
        {
            "day" or "days" => new Recurrence(Frequency.Daily, interval),
            "week" or "weeks" => new Recurrence(Frequency.Weekly, interval),
            "month" or "months" => new Recurrence(Frequency.Monthly, interval),
            "year" or "years" => new Recurrence(Frequency.Yearly, interval),
            "weekday" or "weekdays" or "workday" or "workdays" => new Recurrence(Frequency.Weekly, 1, Weekdays.WorkWeek),
            "weekend" or "weekends" => new Recurrence(Frequency.Weekly, 1, Weekdays.Weekend),
            _ => null,
        };

        if (result is not null)
        {
            j++;

            // "every month on the 15th"
            if (result.Frequency == Frequency.Monthly)
            {
                var k = WordAt(tokens, j) == "on" ? j + 1 : j;
                k = WordAt(tokens, k) == "the" ? k + 1 : k;
                if (k > j && OrdinalDayRegex().Match(WordAt(tokens, k)) is { Success: true } onDay)
                {
                    var dom = int.Parse(onDay.Groups[1].Value, CultureInfo.InvariantCulture);
                    if (dom is >= 1 and <= 31)
                    {
                        result = result with { DayOfMonth = dom };
                        j = k + 1;
                    }
                }
            }
        }
        else if (OrdinalDayRegex().Match(word) is { Success: true } ordinal)
        {
            // "every 15th" -> monthly on the 15th
            var day = int.Parse(ordinal.Groups[1].Value, CultureInfo.InvariantCulture);
            if (day is < 1 or > 31)
            {
                return false;
            }

            result = new Recurrence(Frequency.Monthly, interval, DayOfMonth: day);
            j++;
        }
        else
        {
            var days = Weekdays.None;
            while (j < tokens.Count)
            {
                var w = WordAt(tokens, j);
                if (w is "and" or "&" && days != Weekdays.None && TryWeekday(WordAt(tokens, j + 1), out _))
                {
                    j++;
                    continue;
                }

                if (!TryWeekday(w, out var dow))
                {
                    break;
                }

                days |= dow.ToFlag();
                j++;
            }

            if (days == Weekdays.None)
            {
                return false;
            }

            result = new Recurrence(Frequency.Weekly, interval, days);
        }

        // "every 3 days after completion" is the long form of "every! 3 days"
        if (WordAt(tokens, j) is "after" or "from" && WordAt(tokens, j + 1) == "completion")
        {
            fromCompletion = true;
            j += 2;
        }

        rule = (result with { FromCompletion = fromCompletion }).Normalize();
        used = j - i;
        return true;
    }

    private static bool TryTimesPer(List<Token> tokens, int i, out int count, out Frequency? unit, out int used)
    {
        count = 0;
        unit = null;
        used = 0;
        var word = WordAt(tokens, i);
        var j = i + 1;

        // "3x", "3x/week", "3/week" (a bare number isn't a count)
        if (TimesShortRegex().Match(word) is { Success: true } shortForm && (word.Contains('x') || word.Contains('×') || shortForm.Groups[2].Success))
        {
            count = int.Parse(shortForm.Groups[1].Value, CultureInfo.InvariantCulture);
            if (shortForm.Groups[2].Success)
            {
                unit = ParseUnit(shortForm.Groups[2].Value);
                used = 1;
                return unit is not null && count > 0;
            }
        }
        else if (word == "once")
        {
            count = 1;
        }
        else if (word == "twice")
        {
            count = 2;
        }
        else if (int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && WordAt(tokens, j) is "times" or "x")
        {
            count = n;
            j++;
        }
        else
        {
            return false;
        }

        // optional "a week" / "per week" / "/week"
        var connector = WordAt(tokens, j);
        if (connector is "a" or "per" or "each" or "every" or "/")
        {
            unit = ParseUnit(WordAt(tokens, j + 1));
            if (unit is not null)
            {
                j += 2;
            }
        }
        else if (connector.StartsWith('/'))
        {
            unit = ParseUnit(connector[1..]);
            if (unit is not null)
            {
                j++;
            }
        }

        if (count <= 0 || (unit is null && word is "once" or "twice"))
        {
            return false;
        }

        used = j - i;
        return true;
    }

    private static Frequency? ParseUnit(string word) => word.TrimEnd('s') switch
    {
        "day" => Frequency.Daily,
        "week" or "wk" => Frequency.Weekly,
        "month" or "mo" => Frequency.Monthly,
        "year" or "yr" => Frequency.Yearly,
        _ => null,
    };

    // ------------------------------------------------------------------ dates

    private static bool TryDate(List<Token> tokens, int i, DateOnly today, out DateOnly date, out int used)
    {
        date = today;
        used = 0;
        var word = WordAt(tokens, i);

        if (word is "on" or "due")
        {
            if (TryDate(tokens, i + 1, today, out date, out var inner))
            {
                used = inner + 1;
                return true;
            }

            return false;
        }

        switch (word)
        {
            case "today" or "tod" or "tonight":
                used = 1;
                return true;
            case "yesterday":
                date = today.AddDays(-1);
                used = 1;
                return true;
            case "tomorrow" or "tmr" or "tmrw" or "tom":
                date = today.AddDays(1);
                used = 1;
                return true;
            case "weekend":
                date = NextWeekday(today, DayOfWeek.Saturday, includeToday: true);
                used = 1;
                return true;
        }

        var next = WordAt(tokens, i + 1);

        if (word == "this")
        {
            if (next == "weekend")
            {
                date = NextWeekday(today, DayOfWeek.Saturday, includeToday: true);
                used = 2;
                return true;
            }

            if (TryWeekday(next, out var thisDay))
            {
                date = NextWeekday(today, thisDay, includeToday: true);
                used = 2;
                return true;
            }

            return false;
        }

        if (word == "next")
        {
            switch (next)
            {
                case "week":
                    date = today.StartOfWeek().AddDays(7);
                    used = 2;
                    return true;
                case "month":
                    date = today.StartOfMonth().AddMonths(1);
                    used = 2;
                    return true;
                case "year":
                    date = new DateOnly(today.Year + 1, 1, 1);
                    used = 2;
                    return true;
                case "weekend":
                    date = today.StartOfWeek().AddDays(12);
                    used = 2;
                    return true;
            }

            if (TryWeekday(next, out var nextDay))
            {
                // "next monday" = the Monday of next week
                date = today.StartOfWeek().AddDays(7 + nextDay.IsoOffset());
                used = 2;
                return true;
            }

            return false;
        }

        if (word == "in")
        {
            var amountWord = next;
            var amount = amountWord is "a" or "an" or "one" ? 1 : int.TryParse(amountWord, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
            var unit = ParseUnit(WordAt(tokens, i + 2));
            if (amount <= 0 || unit is null)
            {
                return false;
            }

            date = unit switch
            {
                Frequency.Daily => today.AddDays(amount),
                Frequency.Weekly => today.AddDays(7 * amount),
                Frequency.Monthly => today.AddMonths(amount),
                _ => today.AddYears(amount),
            };
            used = 3;
            return true;
        }

        if (TryWeekday(word, out var weekday))
        {
            date = NextWeekday(today, weekday, includeToday: true);
            used = 1;
            return true;
        }

        if (DateOnly.TryParseExact(word, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
        {
            used = 1;
            return true;
        }

        // "dec 25", "december 25th 2027", "25 dec", "25th of december"
        if (TryMonth(word, out var month) && TryDayNumber(next, out var dayOfMonth))
        {
            used = 2;
            return BuildDate(month, dayOfMonth, WordAt(tokens, i + 2), today, ref used, out date);
        }

        if (TryDayNumber(word, out dayOfMonth))
        {
            var offset = next == "of" ? 2 : 1;
            if (TryMonth(WordAt(tokens, i + offset), out month))
            {
                used = offset + 1;
                return BuildDate(month, dayOfMonth, WordAt(tokens, i + used), today, ref used, out date);
            }
        }

        return false;
    }

    private static bool BuildDate(int month, int day, string maybeYear, DateOnly today, ref int used, out DateOnly date)
    {
        date = today;
        var hasYear = maybeYear.Length == 4 && int.TryParse(maybeYear, NumberStyles.None, CultureInfo.InvariantCulture, out var year);
        if (!hasYear)
        {
            year = today.Year;
        }
        else
        {
            year = int.Parse(maybeYear, CultureInfo.InvariantCulture);
        }

        if (day > DateTime.DaysInMonth(year, month))
        {
            used = 0;
            return false;
        }

        date = new DateOnly(year, month, day);
        if (hasYear)
        {
            used++;
        }
        else if (date < today)
        {
            var nextYear = today.Year + 1;
            date = new DateOnly(nextYear, month, Math.Min(day, DateTime.DaysInMonth(nextYear, month)));
        }

        return true;
    }

    private static DateOnly NextWeekday(DateOnly from, DayOfWeek day, bool includeToday)
    {
        var delta = ((int)day - (int)from.DayOfWeek + 7) % 7;
        if (delta == 0 && !includeToday)
        {
            delta = 7;
        }

        return from.AddDays(delta);
    }

    private static bool TryWeekday(string word, out DayOfWeek day)
    {
        day = default;
        if (word.Length < 2)
        {
            return false;
        }

        foreach (var candidate in Enum.GetValues<DayOfWeek>())
        {
            var full = candidate.ToString().ToLowerInvariant();
            if (word == full || word == full + "s" || (word.Length >= 3 && full.StartsWith(word, StringComparison.Ordinal) && word.Length <= full.Length && IsKnownAbbreviation(word)))
            {
                day = candidate;
                return true;
            }
        }

        return false;
    }

    private static bool IsKnownAbbreviation(string word) =>
        word is "mon" or "tue" or "tues" or "wed" or "weds" or "thu" or "thur" or "thurs" or "fri" or "sat" or "sun";

    private static bool TryMonth(string word, out int month)
    {
        month = 0;
        if (word.Length < 3)
        {
            return false;
        }

        for (var m = 0; m < 12; m++)
        {
            var full = CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(m + 1).ToLowerInvariant();
            if (word == full || word == MonthNames[m] || (word == "sept" && m == 8))
            {
                month = m + 1;
                return true;
            }
        }

        return false;
    }

    private static bool TryDayNumber(string word, out int day)
    {
        day = 0;
        var match = OrdinalDayRegex().Match(word);
        if (!match.Success && !int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out day))
        {
            return false;
        }

        if (match.Success)
        {
            day = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        }

        return day is >= 1 and <= 31 && word.Length <= 4;
    }

    // ------------------------------------------------------------------ times

    private static bool TryTime(List<Token> tokens, int i, out TimeOnly time, out int used)
    {
        time = default;
        used = 0;
        var word = WordAt(tokens, i);

        if (word == "at" && TryTime(tokens, i + 1, out time, out var inner))
        {
            used = inner + 1;
            return true;
        }

        switch (word)
        {
            case "noon":
                time = new TimeOnly(12, 0);
                used = 1;
                return true;
            case "midnight":
                time = new TimeOnly(23, 59);
                used = 1;
                return true;
        }

        // "5pm", "5:30pm", "17:30"
        if (TimeRegex().Match(word) is { Success: true } m)
        {
            var meridiem = m.Groups[3].Success ? m.Groups[3].Value : null;
            var hasMinutes = m.Groups[2].Success;
            if (meridiem is null && !hasMinutes)
            {
                // "5 pm" (two tokens)
                var nextWord = WordAt(tokens, i + 1);
                if (nextWord is "am" or "pm")
                {
                    meridiem = nextWord;
                    used = 1;
                }
                else
                {
                    return false; // a bare number isn't a time
                }
            }

            if (ToTime(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), hasMinutes ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 0, meridiem, out time))
            {
                used += 1;
                return true;
            }

            used = 0;
        }

        return false;
    }

    private static bool ToTime(int hour, int minute, string? meridiem, out TimeOnly time)
    {
        time = default;
        if (minute is < 0 or > 59)
        {
            return false;
        }

        if (meridiem is not null)
        {
            if (hour is < 1 or > 12)
            {
                return false;
            }

            hour %= 12;
            if (meridiem == "pm")
            {
                hour += 12;
            }
        }
        else if (hour > 23)
        {
            return false;
        }

        time = new TimeOnly(hour, minute);
        return true;
    }

    [GeneratedRegex(@"^p([1-4])$")]
    private static partial Regex PriorityRegex();

    [GeneratedRegex(@"^(\d{1,2})(?:st|nd|rd|th)$")]
    private static partial Regex OrdinalDayRegex();

    [GeneratedRegex(@"^(\d{1,2})(?::(\d{2}))?(am|pm)?$")]
    private static partial Regex TimeRegex();

    [GeneratedRegex(@"^(\d{1,3})(?:x|×)?(?:/([a-z]+))?$")]
    private static partial Regex TimesShortRegex();
}
