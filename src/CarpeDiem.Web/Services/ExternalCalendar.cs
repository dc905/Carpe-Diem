using CarpeDiem.Core.Models;
using System.Net;
using System.Net.Sockets;
using CarpeDiem.Core.Calendar;
using Microsoft.Extensions.Caching.Memory;

namespace CarpeDiem.Web.Services;

/// <summary>
/// Reads the user's own calendar (e.g. Google Calendar's "secret address in iCal format") so classes and
/// shifts appear next to tasks. Feeds are cached for 15 minutes, and the server refuses to connect to
/// private or local network addresses so the feature can't be used to probe the server's network.
/// </summary>
public sealed class ExternalCalendar(IHttpClientFactory httpFactory, IMemoryCache cache, ILogger<ExternalCalendar> logger)
{
    public const string HttpClientName = "external-calendar";
    private const int MaxBytes = 5 * 1024 * 1024;

    public sealed record Result(IReadOnlyList<CalendarEvent> Events, string? Error);

    /// <summary>Events from all of the user's calendars, merged and sorted, each tagged with its calendar's name and colour.</summary>
    public async Task<Result> GetAllAsync(IReadOnlyList<CalendarLink> calendars, DateOnly from, DateOnly to, TimeZoneInfo zone)
    {
        if (calendars.Count == 0)
        {
            return new Result([], null);
        }

        var results = await Task.WhenAll(calendars.Select(async c => (Calendar: c, Result: await GetEventsAsync(c.Url, from, to, zone))));
        var events = results
            .SelectMany(r => r.Result.Events.Select(e => e with { Source = r.Calendar.Name, Color = r.Calendar.Color }))
            .OrderBy(e => !e.AllDay)
            .ThenBy(e => e.Start)
            .ToList();
        var failed = results.Where(r => r.Result.Error is not null).Select(r => r.Calendar.Name).ToList();
        var error = failed.Count == 0 ? null : $"Couldn't load {Format.JoinNames(failed)} right now.";
        return new Result(events, error);
    }

    public async Task<Result> GetEventsAsync(string? url, DateOnly from, DateOnly to, TimeZoneInfo zone)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return new Result([], null);
        }

        if (!TryNormalize(url, out var uri))
        {
            return new Result([], "That calendar link isn't a valid https or webcal address.");
        }

        try
        {
            var ics = await cache.GetOrCreateAsync("ics:" + uri, async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(15);
                entry.Size = 1;
                return await DownloadAsync(uri);
            });

            return new Result(IcsReader.Read(ics ?? string.Empty, from, to, zone), null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or IOException)
        {
            logger.LogInformation(ex, "Couldn't read calendar feed {Host}", uri.Host);
            cache.Remove("ics:" + uri);
            return new Result([], "Couldn't load your calendar right now.");
        }
    }

    /// <summary>webcal:// links are https underneath; plain http and other schemes are refused.</summary>
    public static bool TryNormalize(string url, out Uri uri)
    {
        var text = url.Trim();
        if (text.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase))
        {
            text = "https://" + text["webcal://".Length..];
        }

        return Uri.TryCreate(text, UriKind.Absolute, out uri!) && uri.Scheme == Uri.UriSchemeHttps && !string.IsNullOrEmpty(uri.Host);
    }

    private async Task<string> DownloadAsync(Uri uri)
    {
        using var client = httpFactory.CreateClient(HttpClientName);
        using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > MaxBytes)
        {
            throw new InvalidOperationException("Calendar feed too large.");
        }

        await using var stream = await response.Content.ReadAsStreamAsync();
        using var limited = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(buffer)) > 0)
        {
            if (limited.Length + read > MaxBytes)
            {
                throw new InvalidOperationException("Calendar feed too large.");
            }

            limited.Write(buffer, 0, read);
        }

        return System.Text.Encoding.UTF8.GetString(limited.ToArray());
    }

    /// <summary>
    /// Connection guard: resolves the host and only connects to public addresses, checked at connect time
    /// (so a DNS answer can't switch to a private address after validation).
    /// </summary>
    public static SocketsHttpHandler CreateHandler() => new()
    {
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 3,
        ConnectTimeout = TimeSpan.FromSeconds(10),
        ConnectCallback = async (context, cancellationToken) =>
        {
            var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken);
            var allowed = addresses.Where(IsPublic).ToArray();
            if (allowed.Length == 0)
            {
                throw new HttpRequestException($"Refusing to connect to {context.DnsEndPoint.Host}: not a public address.");
            }

            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(allowed, context.DnsEndPoint.Port, cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        },
    };

    public static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any) || address.Equals(IPAddress.Broadcast))
        {
            return false;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return !(b[0] == 10
                || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                || (b[0] == 192 && b[1] == 168)
                || (b[0] == 169 && b[1] == 254)
                || (b[0] == 100 && b[1] >= 64 && b[1] <= 127)
                || b[0] == 0
                || b[0] >= 224);
        }

        return !(address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast
            || (address.GetAddressBytes()[0] & 0xFE) == 0xFC); // fc00::/7 unique local
    }
}
