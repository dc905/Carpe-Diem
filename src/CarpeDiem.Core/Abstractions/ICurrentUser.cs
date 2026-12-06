namespace CarpeDiem.Core.Abstractions;

/// <summary>The signed-in user that services act for.</summary>
public interface ICurrentUser
{
    /// <summary>The user's id. Throws if nobody is signed in.</summary>
    string UserId { get; }

    /// <summary>IANA or Windows time zone id; decides when the user's day (and streak period) starts.</summary>
    string? TimeZoneId { get; }
}
