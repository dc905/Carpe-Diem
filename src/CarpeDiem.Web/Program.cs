using CarpeDiem.Core.Abstractions;
using CarpeDiem.Web.Components;
using CarpeDiem.Web.Components.Account;
using CarpeDiem.Web.Services;
using CarpeDiem.Web.Setup;
using Microsoft.AspNetCore.Components.Authorization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;

var builder = WebApplication.CreateBuilder(args);

// Hosts like Render and Railway tell the app which port to listen on.
if (Environment.GetEnvironmentVariable("PORT") is { Length: > 0 } port)
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}

// Storage and sign-in (database, Identity, Google / Apple) are wired up in one place.
builder.AddCarpeDiemData();
builder.AddCarpeDiemIdentity();

builder.Services.AddHttpContextAccessor();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<AuthenticationStateProvider, RevalidatingAuthStateProvider>();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddScoped<IChangeNotifier, UserChangeNotifier>();
builder.Services.AddScoped<IClock>(sp =>
{
    var user = sp.GetRequiredService<ICurrentUser>();
    var fallback = ZonedClock.ResolveZone(builder.Configuration["CarpeDiem:DefaultTimeZone"], TimeZoneInfo.Utc);
    return new ZonedClock(ZonedClock.ResolveZone(user.TimeZoneId, fallback));
});
builder.Services.AddScoped<TaskEditorState>();
builder.Services.AddScoped<HabitEditorState>();
builder.Services.AddScoped<TaskLookups>();

builder.Services.AddHttpClient<IMailer, ResendMailer>();
builder.Services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = TimeSpan.FromHours(2));

// Sign-in, sign-up and password-reset pages: 20 requests a minute per IP address, to slow down guessing.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("account", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
    options.OnRejected = async (context, token) =>
    {
        context.HttpContext.Response.ContentType = "text/plain";
        await context.HttpContext.Response.WriteAsync("Too many attempts. Please wait a minute and try again.", token);
    };
});

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Hosts like Render and Fly.io terminate HTTPS in front of the app.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

await app.InitializeCarpeDiemAsync();

app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.UseAntiforgery();

app.MapAccountEndpoints();

// Backup download: the signed-in user's data as one JSON file.
app.MapGet("/export", async (IAccountDataService data, IClock clock) =>
    Results.File(await data.ExportAsync(), "application/json", $"carpe-diem-{clock.Today:yyyy-MM-dd}.json"))
    .RequireAuthorization();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
