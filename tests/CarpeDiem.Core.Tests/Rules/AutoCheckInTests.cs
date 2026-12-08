using CarpeDiem.Core.Rules;
using Xunit;

namespace CarpeDiem.Core.Tests.Rules;

public class AutoCheckInTests
{
    private static readonly TimeZoneInfo Montreal = TimeZoneInfo.FindSystemTimeZoneById("America/Toronto");

    [Theory]
    [InlineData("github:dc905", "github:dc905")]
    [InlineData("GitHub:@dc905", "github:dc905")]
    [InlineData("github:https://github.com/dc905/Carpe-Diem", "github:dc905")]
    [InlineData("github:bad name", null)]
    [InlineData("github:-dash", null)]
    [InlineData("strava:123", null)]
    [InlineData("", null)]
    public void Normalizes_input(string input, string? expected) => Assert.Equal(expected, AutoCheckIn.Normalize(input));

    [Fact]
    public void Reads_push_days_in_the_users_time_zone()
    {
        const string json = """
        [
          {"type":"PushEvent","created_at":"2026-12-08T03:30:00Z"},
          {"type":"PushEvent","created_at":"2026-12-08T15:00:00Z"},
          {"type":"WatchEvent","created_at":"2026-12-06T15:00:00Z"},
          {"type":"CreateEvent","created_at":"2026-12-05T15:00:00Z","payload":{"ref_type":"repository"}},
          {"type":"CreateEvent","created_at":"2026-12-04T15:00:00Z","payload":{"ref_type":"branch"}},
          {"type":"PullRequestEvent","created_at":"2026-12-03T15:00:00Z","payload":{"action":"closed","pull_request":{"merged":true}}},
          {"type":"PullRequestEvent","created_at":"2026-12-02T15:00:00Z","payload":{"action":"opened","pull_request":{"merged":false}}}
        ]
        """;

        var days = AutoCheckIn.GitHubActiveDays(json, Montreal);

        // 03:30 UTC on the 8th is still the evening of the 7th in Montreal.
        Assert.Equal("2026-12-03 2026-12-05 2026-12-07 2026-12-08", string.Join(' ', days.OrderBy(d => d).Select(d => d.ToString("yyyy-MM-dd"))));
    }

    [Fact]
    public void Ignores_unexpected_payloads() => Assert.Empty(AutoCheckIn.GitHubActiveDays("""{"message":"Not Found"}""", Montreal));
}

public class MoreAutoCheckInTests
{
    private static readonly TimeZoneInfo Montreal = TimeZoneInfo.FindSystemTimeZoneById("America/Toronto");

    [Theory]
    [InlineData("chesscom:Hikaru", "chesscom:hikaru")]
    [InlineData("chesscom:https://www.chess.com/member/MagnusCarlsen", "chesscom:magnuscarlsen")]
    [InlineData("leetcode:https://leetcode.com/u/dc905/", "leetcode:dc905")]
    [InlineData("leetcode:dc_905", "leetcode:dc_905")]
    [InlineData("strava:123", null)]
    [InlineData("chesscom:no spaces", null)]
    public void Normalizes_other_providers(string input, string? expected) => Assert.Equal(expected, AutoCheckIn.Normalize(input));

    [Fact]
    public void Reads_chess_com_games_in_local_time()
    {
        // 1765166400 = 2025-12-08 04:00 UTC, still Dec 7 in Montreal; 1765206000 = 2025-12-08 15:00 UTC.
        const string json = """{"games":[{"end_time":1765166400},{"end_time":1765206000},{"url":"no end"}]}""";
        Assert.Equal("2025-12-07 2025-12-08", string.Join(' ', AutoCheckIn.ChessComActiveDays(json, Montreal).OrderBy(d => d).Select(d => d.ToString("yyyy-MM-dd"))));
        Assert.Empty(AutoCheckIn.ChessComActiveDays("""{"code":0,"message":"not found"}""", Montreal));
    }

    [Fact]
    public void Reads_leetcode_submission_calendar()
    {
        const string json = """{"data":{"matchedUser":{"submissionCalendar":"{\"1765152000\": 3, \"1765238400\": 0}"}}}""";
        Assert.Equal("2025-12-08", string.Join(' ', AutoCheckIn.LeetCodeActiveDays(json).Select(d => d.ToString("yyyy-MM-dd"))));
        Assert.Empty(AutoCheckIn.LeetCodeActiveDays("""{"data":{"matchedUser":null}}"""));
    }

    [Fact]
    public void Finds_the_provider_and_user()
    {
        Assert.Equal("Chess.com", AutoCheckIn.ProviderOf("chesscom:hikaru")!.Name);
        Assert.Equal("hikaru", AutoCheckIn.UserOf("chesscom:hikaru"));
        Assert.Null(AutoCheckIn.ProviderOf("strava:1"));
    }
}

public class HevyTests
{
    [Fact]
    public void Reads_workouts_in_local_time_and_normalizes_the_link()
    {
        var montreal = TimeZoneInfo.FindSystemTimeZoneById("America/Toronto");
        const string json = """{"page":1,"page_count":4,"workouts":[{"start_time":"2026-12-08T03:00:00Z"},{"start_time":"2026-12-06T17:30:00+00:00"},{"title":"no time"}]}""";
        var (days, oldest, pages) = AutoCheckIn.HevyWorkouts(json, montreal);
        Assert.Equal("2026-12-06 2026-12-07", string.Join(' ', days.OrderBy(d => d).Select(d => d.ToString("yyyy-MM-dd"))));
        Assert.Equal(new DateTime(2026, 12, 6, 17, 30, 0, DateTimeKind.Utc), oldest);
        Assert.Equal(4, pages);
        Assert.Equal("hevy:account", AutoCheckIn.Normalize("hevy:anything"));
        Assert.True(AutoCheckIn.ProviderOf("hevy:account")!.NeedsKey);
    }
}
