using Microsoft.AspNetCore.Identity;

namespace CarpeDiem.Data;

/// <summary>A Carpe Diem account.</summary>
public sealed class AppUser : IdentityUser
{
    /// <summary>First name or nickname shown in greetings.</summary>
    [PersonalData]
    public string? DisplayName { get; set; }

    /// <summary>IANA time zone id (e.g. America/Toronto); decides when the user's day starts.</summary>
    [PersonalData]
    public string? TimeZone { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
