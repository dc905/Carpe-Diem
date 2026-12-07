using CarpeDiem.Core.Calendar;

namespace CarpeDiem.Core.Tests.Calendar;

public class IcsTests
{
    private static readonly TimeZoneInfo Toronto = TimeZoneInfo.FindSystemTimeZoneById("America/Toronto");

    private const string Classes = """
        BEGIN:VCALENDAR
        VERSION:2.0
        PRODID:-//Google Inc//Google Calendar 70.9054//EN
        BEGIN:VEVENT
        DTSTART;TZID=America/Toronto:20260908T083000
        DTEND;TZID=America/Toronto:20260908T094500
        RRULE:FREQ=WEEKLY;UNTIL=20261208T045959Z;BYDAY=TU,TH
        EXDATE;TZID=America/Toronto:20261013T083000
        UID:soen363@google.com
        SUMMARY:SOEN 363 lecture
        LOCATION:H-937\, Hall Building
        END:VEVENT
        BEGIN:VEVENT
        DTSTART;TZID=America/Toronto:20261015T100000
        DTEND;TZID=America/Toronto:20261015T111500
        RECURRENCE-ID;TZID=America/Toronto:20261015T083000
        UID:soen363@google.com
        SUMMARY:SOEN 363 lecture (moved)
        END:VEVENT
        BEGIN:VEVENT
        DTSTART:20261206T190000Z
        DTEND:20261206T230000Z
        UID:shift-1
        SUMMARY:Shift at the restaurant
        END:VEVENT
        BEGIN:VEVENT
        DTSTART;VALUE=DATE:20261225
        DTEND;VALUE=DATE:20261226
        UID:xmas
        SUMMARY:Christmas
        END:VEVENT
        BEGIN:VEVENT
        DTSTART:20261207T150000Z
        DURATION:PT1H
        UID:cancelled
        STATUS:CANCELLED
        SUMMARY:Cancelled meeting
        END:VEVENT
        END:VCALENDAR
        """;

    [Fact]
    public void Expands_weekly_classes_in_the_window()
    {
        var events = IcsReader.Read(Classes, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 7), Toronto);

        var lectures = events.Where(e => e.Title == "SOEN 363 lecture").ToList();
        Assert.Equal(new[] { new DateTime(2026, 12, 1, 8, 30, 0), new DateTime(2026, 12, 3, 8, 30, 0) }, lectures.Select(e => e.Start));
        Assert.Equal(new DateTime(2026, 12, 1, 9, 45, 0), lectures[0].End);
        Assert.Equal("H-937, Hall Building", lectures[0].Location);
    }

    [Fact]
    public void Until_ends_the_series()
    {
        var events = IcsReader.Read(Classes, new DateOnly(2026, 12, 8), new DateOnly(2026, 12, 20), Toronto);

        Assert.DoesNotContain(events, e => e.Title.StartsWith("SOEN 363"));
    }

    [Fact]
    public void Exdates_and_moved_occurrences_are_respected()
    {
        var events = IcsReader.Read(Classes, new DateOnly(2026, 10, 12), new DateOnly(2026, 10, 16), Toronto);

        Assert.Equal(
            new[] { "SOEN 363 lecture (moved) 10:00" },
            events.Select(e => $"{e.Title} {e.Start:HH:mm}"));
    }

    [Fact]
    public void Utc_times_convert_to_the_users_zone_and_cancelled_events_are_skipped()
    {
        var events = IcsReader.Read(Classes, new DateOnly(2026, 12, 6), new DateOnly(2026, 12, 7), Toronto);

        var shift = Assert.Single(events);
        Assert.Equal(new DateTime(2026, 12, 6, 14, 0, 0), shift.Start);
        Assert.False(shift.AllDay);
    }

    [Fact]
    public void All_day_events_stay_on_their_date()
    {
        var events = IcsReader.Read(Classes, new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 25), Toronto);

        var christmas = Assert.Single(events);
        Assert.True(christmas.AllDay);
        Assert.Equal(new DateOnly(2026, 12, 25), christmas.Date);
    }

    [Fact]
    public void Count_limits_a_daily_series()
    {
        const string ics = "BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:x\r\nSUMMARY:Stand-up\r\nDTSTART:20261201T140000\r\nDTEND:20261201T141500\r\nRRULE:FREQ=DAILY;COUNT=3\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";

        var events = IcsReader.Read(ics, new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 31), Toronto);

        Assert.Equal(3, events.Count);
        Assert.Equal(new DateTime(2026, 12, 3, 14, 0, 0), events[^1].Start);
    }

    [Fact]
    public void Written_feeds_read_back()
    {
        var items = new[]
        {
            new FeedItem("a@carpediem", "Submit lab; part 1, final", "Remember\nthe appendix", new DateOnly(2026, 12, 8), new DateTime(2026, 12, 8, 22, 0, 0, DateTimeKind.Utc), 45),
            new FeedItem("b@carpediem", "Pay rent", null, new DateOnly(2027, 1, 1), null),
            new FeedItem("c@carpediem", new string('x', 200), null, new DateOnly(2026, 12, 9), null),
        };

        var ics = IcsWriter.Write("Carpe Diem tasks", items, new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc));
        var events = IcsReader.Read(ics, new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 31), Toronto);

        Assert.All(ics.Split("\r\n"), line => Assert.True(System.Text.Encoding.UTF8.GetByteCount(line) <= 75));
        Assert.Equal(3, events.Count);
        Assert.Equal("Submit lab; part 1, final", events[0].Title);
        Assert.Equal(new DateTime(2026, 12, 8, 17, 0, 0), events[0].Start);
        Assert.Equal(new DateTime(2026, 12, 8, 17, 45, 0), events[0].End);
        Assert.Equal(new string('x', 200), events[1].Title);
        Assert.True(events[2].AllDay);
    }
}
