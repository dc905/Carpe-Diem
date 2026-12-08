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
