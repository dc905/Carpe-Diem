using System.Net.Http.Json;

namespace CarpeDiem.Web.Services;

/// <summary>Sends transactional email (password resets).</summary>
public interface IMailer
{
    /// <summary>False when no email provider is configured; the app then shows a hint instead of pretending to send.</summary>
    bool IsConfigured { get; }

    Task SendAsync(string to, string subject, string html, CancellationToken cancellationToken = default);
}

/// <summary>
/// Sends through Resend's HTTP API (https://resend.com, free tier is plenty for personal use).
/// Configure <c>Email:ResendApiKey</c> and <c>Email:From</c>.
/// </summary>
public sealed class ResendMailer(HttpClient http, IConfiguration config, ILogger<ResendMailer> logger) : IMailer
{
    private string? ApiKey => config["Email:ResendApiKey"];

    private string From => config["Email:From"] is { Length: > 0 } from ? from : "Carpe Diem <onboarding@resend.dev>";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);

    public async Task SendAsync(string to, string subject, string html, CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
        {
            logger.LogWarning("Email isn't configured; not sending \"{Subject}\". Set Email:ResendApiKey to enable it.", subject);
            return;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.resend.com/emails")
        {
            Content = JsonContent.Create(new { from = From, to = new[] { to }, subject, html }),
        };
        request.Headers.Authorization = new("Bearer", ApiKey);

        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            // Never surface provider errors to the page (it would reveal whether an account exists).
            logger.LogError("Resend refused the email: {Status} {Body}", (int)response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken));
        }
    }
}
