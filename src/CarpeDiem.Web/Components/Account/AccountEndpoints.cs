using System.Security.Claims;
using CarpeDiem.Data;
using CarpeDiem.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace CarpeDiem.Web.Components.Account;

/// <summary>
/// Sign-in steps that must set or clear the sign-in cookie, so they run as plain HTTP endpoints
/// rather than inside the interactive Blazor connection.
/// </summary>
public static class AccountEndpoints
{
    public static IEndpointRouteBuilder MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        var account = app.MapGroup("/account");

        account.MapPost("/logout", async (SignInManager<AppUser> signIn) =>
        {
            await signIn.SignOutAsync();
            return Results.LocalRedirect("~/account/login");
        });

        // "Continue with Google / Apple": hand off to the provider.
        account.MapPost("/external-login", (
            HttpContext context,
            SignInManager<AppUser> signIn,
            [FromForm] string provider,
            [FromForm] string? returnUrl) =>
        {
            var redirect = $"/account/external-callback?returnUrl={Uri.EscapeDataString(SafeReturnUrl(returnUrl))}";
            var properties = signIn.ConfigureExternalAuthenticationProperties(provider, redirect);
            return TypedResults.Challenge(properties, [provider]);
        }).RequireRateLimiting("account");

        // The provider sends the user back here.
        account.MapGet("/external-callback", async (
            HttpContext context,
            SignInManager<AppUser> signIn,
            UserManager<AppUser> users,
            string? returnUrl) =>
        {
            var target = SafeReturnUrl(returnUrl);
            var info = await signIn.GetExternalLoginInfoAsync();
            if (info is null)
            {
                return Results.LocalRedirect("~/account/login?error=external");
            }

            // Returning user: sign straight in.
            var result = await signIn.ExternalLoginSignInAsync(info.LoginProvider, info.ProviderKey, isPersistent: true, bypassTwoFactor: true);
            if (result.Succeeded)
            {
                return Results.LocalRedirect(target);
            }

            if (result.IsLockedOut)
            {
                return Results.LocalRedirect("~/account/login?error=locked");
            }

            var email = info.Principal.FindFirstValue(ClaimTypes.Email);
            if (string.IsNullOrWhiteSpace(email))
            {
                return Results.LocalRedirect("~/account/login?error=no-email");
            }

            // Google and Apple verify addresses, so an existing account with the same email is linked.
            var user = await users.FindByEmailAsync(email);
            if (user is null)
            {
                user = new AppUser
                {
                    UserName = email,
                    Email = email,
                    EmailConfirmed = true,
                    DisplayName = info.Principal.FindFirstValue(ClaimTypes.GivenName) ?? info.Principal.FindFirstValue(ClaimTypes.Name),
                    TimeZone = context.Request.Cookies[AppClaims.TimeZoneCookie],
                };
                var created = await users.CreateAsync(user);
                if (!created.Succeeded)
                {
                    return Results.LocalRedirect("~/account/login?error=external");
                }
            }

            var linked = await users.AddLoginAsync(user, info);
            if (!linked.Succeeded && !linked.Errors.Any(e => e.Code == "LoginAlreadyAssociated"))
            {
                return Results.LocalRedirect("~/account/login?error=external");
            }

            await signIn.SignInAsync(user, isPersistent: true, info.LoginProvider);
            return Results.LocalRedirect(target);
        });

        // Permanently deletes the account and everything in it.
        account.MapPost("/delete", async (
            SignInManager<AppUser> signIn,
            UserManager<AppUser> users,
            CarpeDiem.Core.Abstractions.IAccountDataService data,
            ClaimsPrincipal principal,
            [FromForm] string? confirm) =>
        {
            if (!string.Equals(confirm?.Trim(), "DELETE", StringComparison.Ordinal))
            {
                return Results.LocalRedirect("~/settings");
            }

            if (await users.GetUserAsync(principal) is { } user)
            {
                await data.DeleteAllAsync();
                await users.DeleteAsync(user);
            }

            await signIn.SignOutAsync();
            return Results.LocalRedirect("~/account/login?error=deleted");
        }).RequireAuthorization();

        // Re-issues the cookie after the profile changes (name, time zone) so the new values apply everywhere.
        account.MapGet("/refresh", async (
            SignInManager<AppUser> signIn,
            UserManager<AppUser> users,
            ClaimsPrincipal principal,
            string? returnUrl) =>
        {
            if (await users.GetUserAsync(principal) is { } user)
            {
                await signIn.RefreshSignInAsync(user);
            }

            return Results.LocalRedirect(SafeReturnUrl(returnUrl));
        }).RequireAuthorization();

        return app;
    }

    /// <summary>Only allows redirects inside this site, so a link can't bounce users to a look-alike page.</summary>
    public static string SafeReturnUrl(string? returnUrl)
    {
        if (string.IsNullOrWhiteSpace(returnUrl))
        {
            return "~/";
        }

        var url = returnUrl.Trim();
        if (!url.StartsWith('/') || url.StartsWith("//") || url.StartsWith("/\\"))
        {
            url = "/" + url.TrimStart('/');
            if (url.StartsWith("//"))
            {
                return "~/";
            }
        }

        return "~" + url;
    }
}
