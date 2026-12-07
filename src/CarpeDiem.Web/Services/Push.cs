using System.Net;
using System.Text.Json;
using CarpeDiem.Core.Models;
using CarpeDiem.Core.Push;
using CarpeDiem.Data;

namespace CarpeDiem.Web.Services;

/// <summary>
/// Sends Web Push notifications. The signing keys (VAPID) are created on first use and stored in the
/// database, so there's nothing to configure.
/// </summary>
public sealed class PushSender(IHttpClientFactory httpFactory, AccountLookup lookup, IConfiguration config, ILogger<PushSender> logger)
{
    private const string KeyName = "vapid-keys";
    private static (string Public, string Private)? _keys;
    private static readonly SemaphoreSlim KeyLock = new(1, 1);

    public async Task<string> GetPublicKeyAsync() => (await GetKeysAsync()).Public;

    /// <summary>Sends to every device of a user. Returns how many accepted it.</summary>
    public async Task<int> SendToUserAsync(string userId, PushMessage message, CancellationToken cancellationToken = default)
    {
        var sent = 0;
        foreach (var subscription in await lookup.PushSubscriptionsAsync(userId))
        {
            if (await SendAsync(subscription, message, cancellationToken))
            {
                sent++;
            }
        }

        return sent;
    }

    public async Task<bool> SendAsync(PushSubscription subscription, PushMessage message, CancellationToken cancellationToken = default)
    {
        var keys = await GetKeysAsync();
        var payload = JsonSerializer.SerializeToUtf8Bytes(new { title = message.Title, body = message.Body, url = message.Url, tag = message.Tag });

        byte[] body;
        try
        {
            body = WebPush.Encrypt(payload, subscription.P256dh, subscription.Auth);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or System.Security.Cryptography.CryptographicException)
        {
            logger.LogWarning(ex, "Dropping a push subscription with invalid keys.");
            await lookup.RemovePushSubscriptionAsync(subscription.Id);
            return false;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, subscription.Endpoint) { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new("application/octet-stream");
        request.Content.Headers.ContentEncoding.Add("aes128gcm");
        request.Headers.TryAddWithoutValidation("TTL", "86400");
        request.Headers.TryAddWithoutValidation("Urgency", "normal");
        request.Headers.TryAddWithoutValidation("Authorization", WebPush.VapidAuthorization(subscription.Endpoint, Subject, keys.Public, keys.Private, DateTime.UtcNow));

        try
        {
            using var http = httpFactory.CreateClient("push");
            using var response = await http.SendAsync(request, cancellationToken);
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
            {
                // The browser unsubscribed or the app was removed from the home screen.
                await lookup.RemovePushSubscriptionAsync(subscription.Id);
                return false;
            }

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Push service answered {Status}: {Body}", (int)response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken));
            }

            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Couldn't reach the push service.");
            return false;
        }
    }

    /// <summary>A contact the push services can use; Apple requires a mailto: or https: value.</summary>
    private string Subject => config["Push:Subject"] is { Length: > 0 } subject ? subject : "mailto:carpe-diem@users.noreply.github.com";

    private async Task<(string Public, string Private)> GetKeysAsync()
    {
        if (_keys is { } cached)
        {
            return cached;
        }

        await KeyLock.WaitAsync();
        try
        {
            var stored = await lookup.GetOrAddSecretAsync(KeyName, () =>
            {
                var (pub, priv) = WebPush.CreateVapidKeys();
                return JsonSerializer.Serialize(new[] { pub, priv });
            });
            var pair = JsonSerializer.Deserialize<string[]>(stored)!;
            _keys = (pair[0], pair[1]);
            return _keys.Value;
        }
        finally
        {
            KeyLock.Release();
        }
    }
}
