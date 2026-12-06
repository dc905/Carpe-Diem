namespace CarpeDiem.Core.Abstractions;

/// <summary>The current time in the user's time zone. "Today" decides which streak period we're in.</summary>
public interface IClock
{
    DateTime Now { get; }

    DateOnly Today => DateOnly.FromDateTime(Now);
}
