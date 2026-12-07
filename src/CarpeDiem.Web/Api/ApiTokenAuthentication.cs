using System.Security.Claims;
using System.Text.Encodings.Web;
using CarpeDiem.Data;
using CarpeDiem.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace CarpeDiem.Web.Api;

/// <summary>Signs in API requests that carry a personal access token: <c>Authorization: Bearer cd_…</c>.</summary>
public sealed class ApiTokenAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    AccountLookup lookup)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "ApiToken";
    public const string Policy = "Api";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        var account = await lookup.FindByApiTokenAsync(header["Bearer ".Length..].Trim());
        if (account is null)
        {
            return AuthenticateResult.Fail("Unknown or revoked token.");
        }

        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, account.UserId) };
        if (account.TimeZone is { } zone)
        {
            claims.Add(new Claim(AppClaims.TimeZone, zone));
        }

        if (account.DisplayName is { } name)
        {
            claims.Add(new Claim(AppClaims.DisplayName, name));
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName));
    }
}
