using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace CarpeDiem.Web.Services;

/// <summary>
/// Hevy API keys are private, so they're encrypted with the app's data-protection keys (stored in the database)
/// before being saved, and only decrypted by the background sync.
/// </summary>
public static class HevyKeys
{
    private const string Purpose = "CarpeDiem.IntegrationKeys.v1";

    public static string Protect(IDataProtectionProvider protection, string key) =>
        protection.CreateProtector(Purpose).Protect(key.Trim());

    public static string? Unprotect(IDataProtectionProvider protection, string stored)
    {
        try
        {
            return protection.CreateProtector(Purpose).Unprotect(stored);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>Checks a key with Hevy before saving it. Returns null if it works, or what went wrong.</summary>
    public static async Task<string?> CheckAsync(IHttpClientFactory httpFactory, string key, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.hevyapp.com/v1/workouts?page=1&pageSize=1");
            request.Headers.Add("api-key", key.Trim());
            using var response = await httpFactory.CreateClient(AutoCheckInWorker.HttpClientName).SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode ? null
                : response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden
                    ? "Hevy didn't accept that key. Copy it again from hevy.com → Settings → Developer (needs Hevy Pro)."
                    : $"Hevy answered {(int)response.StatusCode}. Try again in a minute.";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return "Couldn't reach Hevy right now. Try again in a minute.";
        }
    }
}
