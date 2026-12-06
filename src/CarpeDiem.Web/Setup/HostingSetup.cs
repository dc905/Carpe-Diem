using CarpeDiem.Data;
using CarpeDiem.Web.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;

namespace CarpeDiem.Web.Setup;

/// <summary>Database, accounts and external sign-in providers.</summary>
public static class HostingSetup
{
    /// <summary>
    /// Uses <c>ConnectionStrings:Default</c> (PostgreSQL, e.g. Supabase) when set; otherwise a local
    /// SQLite file in <c>data/</c>, so the app runs with no setup at all.
    /// </summary>
    public static void AddCarpeDiemData(this WebApplicationBuilder builder)
    {
        var connection = builder.Configuration.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(connection))
        {
            var folder = Path.Combine(builder.Environment.ContentRootPath, "data");
            Directory.CreateDirectory(folder);
            connection = $"Data Source={Path.Combine(folder, "carpe-diem.db")}";
        }

        builder.Services.AddCarpeDiemDatabase(connection);

        // Keep the cookie-encryption keys in the database so redeploys don't sign everyone out.
        builder.Services.AddDataProtection()
            .SetApplicationName("CarpeDiem")
            .PersistKeysToDbContext<AppDbContext>();
    }

    public static void AddCarpeDiemIdentity(this WebApplicationBuilder builder)
    {
        var config = builder.Configuration;
        var authentication = builder.Services
            .AddAuthentication(options =>
            {
                options.DefaultScheme = IdentityConstants.ApplicationScheme;
                options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
            });
        authentication.AddIdentityCookies(cookies => cookies.ApplicationCookie?.Configure(options =>
        {
            options.LoginPath = "/account/login";
            options.LogoutPath = "/account/logout";
            options.ExpireTimeSpan = TimeSpan.FromDays(60);
            options.SlidingExpiration = true;
        }));

        // Each provider only turns on when its keys are configured (see README → Sign-in providers).
        var google = config.GetSection("Authentication:Google");
        if (!string.IsNullOrWhiteSpace(google["ClientId"]) && !string.IsNullOrWhiteSpace(google["ClientSecret"]))
        {
            authentication.AddGoogle(options =>
            {
                options.ClientId = google["ClientId"]!;
                options.ClientSecret = google["ClientSecret"]!;
                options.CallbackPath = "/signin-google";
            });
        }

        var apple = config.GetSection("Authentication:Apple");
        if (!string.IsNullOrWhiteSpace(apple["ClientId"]) && !string.IsNullOrWhiteSpace(apple["PrivateKey"]))
        {
            authentication.AddApple(options =>
            {
                options.ClientId = apple["ClientId"]!;
                options.KeyId = apple["KeyId"];
                options.TeamId = apple["TeamId"]!;
                options.CallbackPath = "/signin-apple";
                options.GenerateClientSecret = true;
                options.PrivateKey = (_, _) => Task.FromResult(apple["PrivateKey"]!.Replace("\\n", "\n").AsMemory());
                options.Scope.Add("name");
                options.Scope.Add("email");
            });
        }

        builder.Services
            .AddIdentityCore<AppUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedAccount = false;
                options.Password.RequiredLength = 8;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Lockout.MaxFailedAccessAttempts = 8;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders()
            .AddClaimsPrincipalFactory<AppClaimsFactory>();
    }

    public static Task InitializeCarpeDiemAsync(this WebApplication app) => app.Services.InitializeDatabaseAsync();
}
