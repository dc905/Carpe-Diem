using System.Net.Http.Json;
using System.Text.Json;
using CarpeDiem.Core.Rules;

namespace CarpeDiem.Web.Services;

/// <summary>
/// Writes the weekly review with Claude (Anthropic API). Optional: without <c>AI:AnthropicApiKey</c> the
/// review page still shows the numbers and the built-in suggestions.
/// Only aggregated numbers and habit names are sent; journal notes and task details stay private.
/// </summary>
public sealed class AiCoach(HttpClient http, IConfiguration config, ILogger<AiCoach> logger)
{
    private string? ApiKey => config["AI:AnthropicApiKey"];

    private string Model => config["AI:Model"] is { Length: > 0 } model ? model : "claude-haiku-5-5";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);

    public async Task<string?> WriteReviewAsync(WeeklySummary summary, string? name, CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
        {
            return null;
        }

        var facts = new
        {
            week = $"{summary.WeekStart:MMM d} to {summary.WeekEnd:MMM d}",
            habitCompletion = Math.Round(summary.HabitRate * 100),
            habits = summary.Habits.Select(h => new { h.Name, done = h.Done, scheduled = h.Scheduled, currentStreak = h.Streak, bestStreak = h.Best, h.HasReminder }),
            summary.TasksCompleted,
            summary.TasksOverdue,
            summary.FocusSessions,
            summary.FocusMinutes,
            moodAverageOutOf5 = summary.MoodAverage is { } m ? Math.Round(m, 1) : (double?)null,
            strongestWeekday = summary.Strongest?.ToString(),
            weakestWeekday = summary.Weakest?.ToString(),
        };

        var prompt = $"""
            You are a warm, practical habit coach inside a habit-tracking app called Carpe Diem.
            Write {(string.IsNullOrWhiteSpace(name) ? "the user" : name)}'s weekly review from these facts (JSON):
            {JsonSerializer.Serialize(facts)}

            Format: plain text, no markdown headings, about 150 words. Three short paragraphs:
            1. What went well (be specific, use the numbers).
            2. What slipped, without guilt.
            3. A plan for next week: exactly three concrete suggestions, each on its own line starting with "• ".
            Speak directly to them ("you"). Don't invent facts that aren't in the data.
            """;

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.anthropic.com/v1/messages")
        {
            Content = JsonContent.Create(new
            {
                model = Model,
                max_tokens = 600,
                messages = new[] { new { role = "user", content = prompt } },
            }),
        };
        request.Headers.Add("x-api-key", ApiKey);
        request.Headers.Add("anthropic-version", "2023-06-01");

        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Anthropic API answered {Status}: {Body}", (int)response.StatusCode, json);
                return null;
            }

            using var doc = JsonDocument.Parse(json);
            return string.Concat(doc.RootElement.GetProperty("content").EnumerateArray()
                .Where(block => block.GetProperty("type").GetString() == "text")
                .Select(block => block.GetProperty("text").GetString())).Trim();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        {
            logger.LogWarning(ex, "Couldn't write the AI review.");
            return null;
        }
    }
}
