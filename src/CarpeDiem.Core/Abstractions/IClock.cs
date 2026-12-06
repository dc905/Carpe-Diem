namespace CarpeDiem.Core.Abstractions;

/// <summary>The current time in the user's time zone. "Today" decides which streak period we're in.</summary>
public interface IClock
{
    DateTime UtcNow { get; }

    TimeZoneInfo TimeZone { get; }

    DateTime Now => TimeZoneInfo.ConvertTimeFromUtc(UtcNow, TimeZone);

    DateOnly Today => DateOnly.FromDateTime(Now);

    /// <summary>Converts a stored UTC time to the user's local time.</summary>
    DateTime ToLocal(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), TimeZone);

    /// <summary>The UTC moment the given local day starts.</summary>
    DateTime StartOfDayUtc(DateOnly date) =>
        TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), TimeZone);
}

/// <summary>A clock in a fixed time zone.</summary>
public sealed class ZonedClock(TimeZoneInfo timeZone, TimeProvider? time = null) : IClock
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public DateTime UtcNow => _time.GetUtcNow().UtcDateTime;

    public TimeZoneInfo TimeZone { get; } = timeZone;

    /// <summary>Resolves an IANA or Windows zone id, falling back to <paramref name="fallback"/> or UTC.</summary>
    public static TimeZoneInfo ResolveZone(string? id, TimeZoneInfo? fallback = null) =>
        !string.IsNullOrWhiteSpace(id) && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone)
            ? zone
            : fallback ?? TimeZoneInfo.Utc;
}
