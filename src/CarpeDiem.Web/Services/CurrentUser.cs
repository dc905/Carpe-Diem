using System.Security.Claims;
using CarpeDiem.Core.Abstractions;
using CarpeDiem.Data;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;

namespace CarpeDiem.Web.Services;

/// <summary>Custom claims stored in the sign-in cookie so every request knows the user's name and time zone.</summary>
public static class AppClaims
{
    public const string DisplayName = "carpe:name";
    public const string TimeZone = "carpe:tz";

    /// <summary>Cookie set by the browser with its time zone (see app.js), used for new accounts.</summary>
    public const string TimeZoneCookie = "carpe_tz";
}

public sealed class AppClaimsFactory(
    UserManager<AppUser> users,
    Microsoft.Extensions.Options.IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<AppUser>(users, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AppUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        if (!string.IsNullOrWhiteSpace(user.DisplayName))
        {
            identity.AddClaim(new Claim(AppClaims.DisplayName, user.DisplayName));
        }

        if (!string.IsNullOrWhiteSpace(user.TimeZone))
        {
            identity.AddClaim(new Claim(AppClaims.TimeZone, user.TimeZone));
        }

        return identity;
    }
}

/// <summary>
/// Reads the signed-in user from the HTTP request (pages rendered on the server) or from the
/// live Blazor connection (interactive pages).
/// </summary>
public sealed class CurrentUser(AuthenticationStateProvider authState, IHttpContextAccessor http) : ICurrentUser
{
    private static readonly ClaimsPrincipal Anonymous = new(new ClaimsIdentity());

    public ClaimsPrincipal Principal
    {
        get
        {
            if (http.HttpContext?.User is { Identity.IsAuthenticated: true } fromRequest)
            {
                return fromRequest;
            }

            try
            {
                // On a Blazor Server connection the state is already known, so this completes synchronously.
                var state = authState.GetAuthenticationStateAsync();
                return state.IsCompletedSuccessfully ? state.Result.User : Anonymous;
            }
            catch (InvalidOperationException)
            {
                return Anonymous; // not inside a Blazor connection
            }
        }
    }

    public bool IsSignedIn => Principal.Identity?.IsAuthenticated == true;

    public string UserId =>
        Principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException("Nobody is signed in.");

    public string? TimeZoneId =>
        Principal.FindFirstValue(AppClaims.TimeZone) ?? http.HttpContext?.Request.Cookies[AppClaims.TimeZoneCookie];

    public string? DisplayName => Principal.FindFirstValue(AppClaims.DisplayName);

    public string? Email => Principal.FindFirstValue(ClaimTypes.Email) ?? Principal.FindFirstValue(ClaimTypes.Name);
}
