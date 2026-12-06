using CarpeDiem.Core.Abstractions;

namespace CarpeDiem.Data;

/// <summary>A clock that reports wall time in a configured time zone, so "today" matches the user's day.</summary>
public sealed class ZonedClock(TimeZoneInfo timeZone, TimeProvider? timeProvider = null) : IClock
{
    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;

    public TimeZoneInfo TimeZone { get; } = timeZone;

    public DateTime Now => TimeZoneInfo.ConvertTime(_time.GetUtcNow(), TimeZone).DateTime;

    public DateOnly Today => DateOnly.FromDateTime(Now);

    /// <summary>Resolves an IANA or Windows zone id, falling back to the machine's local zone.</summary>
    public static ZonedClock FromId(string? timeZoneId) =>
        new(!string.IsNullOrWhiteSpace(timeZoneId) && TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var zone)
            ? zone
            : TimeZoneInfo.Local);
}
