using System.Globalization;
using System.Text;

namespace CarpeDiem.Core.Calendar;

/// <summary>An event on an external calendar, in the user's local time.</summary>
public sealed record CalendarEvent(string Title, DateTime Start, DateTime End, bool AllDay, string? Location, string? Source = null, string? Color = null)
{
    public DateOnly Date => DateOnly.FromDateTime(Start);
}

/// <summary>An item for the outgoing feed.</summary>
public sealed record FeedItem(string Uid, string Title, string? Description, DateOnly Date, DateTime? StartUtc, int DurationMinutes = 30);

/// <summary>Writes iCalendar (RFC 5545) feeds.</summary>
public static class IcsWriter
{
    public static string Write(string calendarName, IEnumerable<FeedItem> items, DateTime nowUtc)
    {
        var sb = new StringBuilder();
        Line(sb, "BEGIN:VCALENDAR");
        Line(sb, "VERSION:2.0");
        Line(sb, "PRODID:-//Carpe Diem//Tasks//EN");
        Line(sb, "CALSCALE:GREGORIAN");
        Line(sb, "METHOD:PUBLISH");
        Line(sb, "X-WR-CALNAME:" + Escape(calendarName));
        Line(sb, "X-PUBLISHED-TTL:PT15M");
        Line(sb, "REFRESH-INTERVAL;VALUE=DURATION:PT15M");

        var stamp = nowUtc.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        foreach (var item in items)
        {
            Line(sb, "BEGIN:VEVENT");
            Line(sb, "UID:" + Escape(item.Uid));
            Line(sb, "DTSTAMP:" + stamp);
            if (item.StartUtc is { } start)
            {
                Line(sb, "DTSTART:" + start.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture));
                Line(sb, "DTEND:" + start.AddMinutes(item.DurationMinutes).ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture));
            }
            else
            {
                Line(sb, "DTSTART;VALUE=DATE:" + item.Date.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
                Line(sb, "DTEND;VALUE=DATE:" + item.Date.AddDays(1).ToString("yyyyMMdd", CultureInfo.InvariantCulture));
            }

            Line(sb, "SUMMARY:" + Escape(item.Title));
            if (!string.IsNullOrWhiteSpace(item.Description))
            {
                Line(sb, "DESCRIPTION:" + Escape(item.Description));
            }

            Line(sb, "END:VEVENT");
        }

        Line(sb, "END:VCALENDAR");
        return sb.ToString();
    }

    public static string Escape(string text) => text
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace(";", "\\;", StringComparison.Ordinal)
        .Replace(",", "\\,", StringComparison.Ordinal)
        .Replace("\r\n", "\\n", StringComparison.Ordinal)
        .Replace("\n", "\\n", StringComparison.Ordinal);

    /// <summary>Writes a content line, folded at 75 octets as the spec requires.</summary>
    private static void Line(StringBuilder sb, string line)
    {
        var bytes = 0;
        var start = 0;
        for (var i = 0; i < line.Length; i++)
        {
            var size = Encoding.UTF8.GetByteCount(line.AsSpan(i, char.IsHighSurrogate(line[i]) && i + 1 < line.Length ? 2 : 1));
            if (bytes + size > (start == 0 ? 75 : 74))
            {
                sb.Append(line, start, i - start).Append("\r\n ");
                start = i;
                bytes = 0;
            }

            bytes += size;
            if (char.IsHighSurrogate(line[i]))
            {
                i++;
            }
        }

        sb.Append(line, start, line.Length - start).Append("\r\n");
    }
}

/// <summary>
/// Reads iCalendar feeds (Google, Apple, Outlook "secret address" links) and expands repeating events
/// into a date window. Handles all-day and timed events, time zones, DAILY/WEEKLY/MONTHLY/YEARLY rules
/// with INTERVAL, COUNT, UNTIL and BYDAY, EXDATE, cancelled events and moved single occurrences.
/// </summary>
public static class IcsReader
{
    private const int MaxOccurrencesPerEvent = 2000;

    public static IReadOnlyList<CalendarEvent> Read(string ics, DateOnly from, DateOnly to, TimeZoneInfo userZone)
    {
        var events = ParseEvents(ics);

        // Single occurrences that were moved or cancelled replace their slot in the series.
        var overridden = events
            .Where(e => e.RecurrenceId is not null)
            .Select(e => (e.Uid, Start: e.RecurrenceId!.ToLocal(userZone)))
            .ToHashSet();

        var windowStart = from.ToDateTime(TimeOnly.MinValue);
        var windowEnd = to.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var result = new List<CalendarEvent>();

        foreach (var e in events)
        {
            if (e.Start is null || e.Cancelled)
            {
                continue;
            }

            var start = e.Start!.ToLocal(userZone);
            var end = e.End?.ToLocal(userZone) ?? (e.Duration is { } d ? start + d : e.Start!.AllDay ? start.AddDays(1) : start.AddHours(1));
            var length = end - start;
            var excluded = e.ExDates.Select(x => x.ToLocal(userZone)).ToHashSet();
            if (e.Rule is not null && e.UntilRaw is not null && ParseDate(e.UntilRaw, new Dictionary<string, string>()) is { } until)
            {
                // UNTIL is inclusive; a date-only UNTIL covers that whole day.
                var limit = until.AllDay
                    ? until.Value.Date.AddDays(1).AddTicks(-1)
                    : (until with { TzId = e.Start!.TzId }).ToLocal(userZone);
                e.Rule = e.Rule with { Until = limit };
            }

            foreach (var occurrence in Occurrences(e, start, windowEnd))
            {
                if (excluded.Contains(occurrence) || (e.RecurrenceId is null && e.Rule is not null && overridden.Contains((e.Uid, occurrence))))
                {
                    continue;
                }

                var occurrenceEnd = occurrence + length;
                if (occurrenceEnd > windowStart && occurrence < windowEnd)
                {
                    result.Add(new CalendarEvent(e.Summary, occurrence, occurrenceEnd, e.Start!.AllDay, e.Location));
                }
            }
        }

        return result.OrderBy(e => e.Start).ThenBy(e => e.Title, StringComparer.Ordinal).ToList();
    }

    private static IEnumerable<DateTime> Occurrences(ParsedEvent e, DateTime start, DateTime windowEnd)
    {
        if (e.Rule is not { } rule)
        {
            yield return start;
            yield break;
        }

        var count = 0;
        var until = rule.Until;
        var interval = Math.Max(1, rule.Interval);

        bool Done(DateTime candidate) =>
            candidate >= windowEnd || (until is { } u && candidate > u) || (rule.Count is { } c && count >= c) || count >= MaxOccurrencesPerEvent;

        switch (rule.Frequency)
        {
            case "WEEKLY":
                var days = rule.ByDay.Count > 0 ? rule.ByDay : [start.DayOfWeek];
                var weekStart = start.Date.AddDays(-(((int)start.DayOfWeek + 6) % 7));
                for (var week = 0; ; week += interval)
                {
                    var anchor = weekStart.AddDays(7 * week);
                    if (anchor >= windowEnd || count >= MaxOccurrencesPerEvent)
                    {
                        yield break;
                    }

                    foreach (var day in days.OrderBy(d => ((int)d + 6) % 7))
                    {
                        var candidate = anchor.AddDays(((int)day + 6) % 7) + start.TimeOfDay;
                        if (candidate < start)
                        {
                            continue;
                        }

                        if (Done(candidate))
                        {
                            yield break;
                        }

                        count++;
                        yield return candidate;
                    }
                }

            default:
                for (var i = 0; ; i++)
                {
                    var candidate = rule.Frequency switch
                    {
                        "DAILY" => start.AddDays((double)i * interval),
                        "MONTHLY" => start.AddMonths(i * interval),
                        "YEARLY" => start.AddYears(i * interval),
                        _ => start,
                    };

                    if (Done(candidate) || (i > 0 && rule.Frequency is not ("DAILY" or "MONTHLY" or "YEARLY")))
                    {
                        yield break;
                    }

                    count++;
                    yield return candidate;
                }
        }
    }

    // ------------------------------------------------------------------ parsing

    private sealed record IcsDate(DateTime Value, bool AllDay, bool Utc, string? TzId)
    {
        public DateTime ToLocal(TimeZoneInfo userZone)
        {
            if (AllDay)
            {
                return Value.Date;
            }

            if (Utc)
            {
                return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(Value, DateTimeKind.Utc), userZone);
            }

            if (TzId is not null && TimeZoneInfo.TryFindSystemTimeZoneById(TzId, out var zone) && zone.Id != userZone.Id)
            {
                var utc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(Value, DateTimeKind.Unspecified), zone);
                return TimeZoneInfo.ConvertTimeFromUtc(utc, userZone);
            }

            return Value; // floating time, or already the user's zone
        }
    }

    private sealed record Rule(string Frequency, int Interval, int? Count, DateTime? Until, List<DayOfWeek> ByDay);

    private sealed class ParsedEvent
    {
        public string Uid { get; set; } = Guid.NewGuid().ToString();
        public string Summary { get; set; } = "(no title)";
        public string? Location { get; set; }
        public IcsDate? Start { get; set; }
        public IcsDate? End { get; set; }
        public TimeSpan? Duration { get; set; }
        public Rule? Rule { get; set; }
        public List<IcsDate> ExDates { get; } = [];
        public IcsDate? RecurrenceId { get; set; }
        public string? UntilRaw { get; set; }
        public bool Cancelled { get; set; }
    }

    private static List<ParsedEvent> ParseEvents(string ics)
    {
        var events = new List<ParsedEvent>();
        ParsedEvent? current = null;

        foreach (var line in Unfold(ics))
        {
            if (line.Equals("BEGIN:VEVENT", StringComparison.OrdinalIgnoreCase))
            {
                current = new ParsedEvent();
                continue;
            }

            if (current is null)
            {
                continue;
            }

            if (line.Equals("END:VEVENT", StringComparison.OrdinalIgnoreCase))
            {
                events.Add(current);
                current = null;
                continue;
            }

            var colon = IndexOfValueColon(line);
            if (colon < 0)
            {
                continue;
            }

            var head = line[..colon];
            var value = line[(colon + 1)..];
            var parts = head.Split(';');
            var name = parts[0].ToUpperInvariant();
            var parameters = parts.Skip(1)
                .Select(p => p.Split('=', 2))
                .Where(p => p.Length == 2)
                .ToDictionary(p => p[0].ToUpperInvariant(), p => p[1].Trim('"'), StringComparer.OrdinalIgnoreCase);

            switch (name)
            {
                case "UID": current.Uid = value; break;
                case "SUMMARY": current.Summary = Unescape(value); break;
                case "LOCATION": current.Location = string.IsNullOrWhiteSpace(value) ? null : Unescape(value); break;
                case "STATUS": current.Cancelled = value.Equals("CANCELLED", StringComparison.OrdinalIgnoreCase); break;
                case "DTSTART": current.Start = ParseDate(value, parameters); break;
                case "DTEND": current.End = ParseDate(value, parameters); break;
                case "DURATION": current.Duration = ParseDuration(value); break;
                case "RECURRENCE-ID": current.RecurrenceId = ParseDate(value, parameters); break;
                case "EXDATE":
                    foreach (var item in value.Split(',', StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (ParseDate(item, parameters) is { } ex)
                        {
                            current.ExDates.Add(ex);
                        }
                    }

                    break;
                case "RRULE":
                    (current.Rule, current.UntilRaw) = ParseRule(value);
                    break;
            }
        }

        return events;
    }

    private static IEnumerable<string> Unfold(string ics)
    {
        var lines = ics.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var sb = new StringBuilder();
        foreach (var raw in lines)
        {
            if (raw.Length > 0 && (raw[0] == ' ' || raw[0] == '\t'))
            {
                sb.Append(raw, 1, raw.Length - 1);
                continue;
            }

            if (sb.Length > 0)
            {
                yield return sb.ToString();
            }

            sb.Clear().Append(raw.TrimEnd('\r'));
        }

        if (sb.Length > 0)
        {
            yield return sb.ToString();
        }
    }

    /// <summary>The first colon that isn't inside a quoted parameter value.</summary>
    private static int IndexOfValueColon(string line)
    {
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            if (line[i] == '"')
            {
                quoted = !quoted;
            }
            else if (line[i] == ':' && !quoted)
            {
                return i;
            }
        }

        return -1;
    }

    private static IcsDate? ParseDate(string value, IReadOnlyDictionary<string, string> parameters)
    {
        value = value.Trim();
        if (value.Length == 8 && DateTime.TryParseExact(value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return new IcsDate(date, true, false, null);
        }

        var utc = value.EndsWith('Z');
        if (DateTime.TryParseExact(value.TrimEnd('Z'), "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            return new IcsDate(time, false, utc, parameters.GetValueOrDefault("TZID"));
        }

        return null;
    }

    private static (Rule? Rule, string? UntilRaw) ParseRule(string value)
    {
        var fields = value.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2))
            .Where(p => p.Length == 2)
            .ToDictionary(p => p[0].ToUpperInvariant(), p => p[1], StringComparer.OrdinalIgnoreCase);

        if (!fields.TryGetValue("FREQ", out var frequency))
        {
            return (null, null);
        }

        var interval = fields.TryGetValue("INTERVAL", out var i) && int.TryParse(i, CultureInfo.InvariantCulture, out var n) ? n : 1;
        int? count = fields.TryGetValue("COUNT", out var c) && int.TryParse(c, CultureInfo.InvariantCulture, out var cn) ? cn : null;
        var byDay = fields.TryGetValue("BYDAY", out var days)
            ? days.Split(',').Select(d => d.Trim()[^2..].ToUpperInvariant() switch
            {
                "MO" => DayOfWeek.Monday,
                "TU" => DayOfWeek.Tuesday,
                "WE" => DayOfWeek.Wednesday,
                "TH" => DayOfWeek.Thursday,
                "FR" => DayOfWeek.Friday,
                "SA" => DayOfWeek.Saturday,
                _ => DayOfWeek.Sunday,
            }).Distinct().ToList()
            : [];

        return (new Rule(frequency.ToUpperInvariant(), interval, count, null, byDay), fields.GetValueOrDefault("UNTIL"));
    }

    private static TimeSpan? ParseDuration(string value)
    {
        // P1D, PT1H30M, P1W
        var match = System.Text.RegularExpressions.Regex.Match(value, @"^([+-])?P(?:(\d+)W)?(?:(\d+)D)?(?:T(?:(\d+)H)?(?:(\d+)M)?(?:(\d+)S)?)?$");
        if (!match.Success)
        {
            return null;
        }

        int Part(int g) => match.Groups[g].Success ? int.Parse(match.Groups[g].Value, CultureInfo.InvariantCulture) : 0;
        return new TimeSpan(Part(2) * 7 + Part(3), Part(4), Part(5), Part(6));
    }

    private static string Unescape(string value) => value
        .Replace("\\n", "\n", StringComparison.OrdinalIgnoreCase)
        .Replace("\\,", ",", StringComparison.Ordinal)
        .Replace("\\;", ";", StringComparison.Ordinal)
        .Replace("\\\\", "\\", StringComparison.Ordinal);
}
