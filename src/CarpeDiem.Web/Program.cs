using CarpeDiem.Core.Abstractions;
using CarpeDiem.Web.Api;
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
builder.Services.AddScoped<UserContextOverride>();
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

// Browser extension: personal access tokens on /api/v1.
builder.Services.AddAuthentication()
    .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, ApiTokenAuthenticationHandler>(ApiTokenAuthenticationHandler.SchemeName, null);
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(ApiTokenAuthenticationHandler.Policy, policy => policy
        .AddAuthenticationSchemes(ApiTokenAuthenticationHandler.SchemeName)
        .RequireAuthenticatedUser());

// Calendar, push notifications, AI review, Todoist import.
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient(ExternalCalendar.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(15))
    .ConfigurePrimaryHttpMessageHandler(ExternalCalendar.CreateHandler);
builder.Services.AddScoped<ExternalCalendar>();
builder.Services.AddHttpClient("push", client => client.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddSingleton<PushSender>();
builder.Services.AddHostedService<ReminderWorker>();
builder.Services.AddHttpClient(AutoCheckInWorker.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(20));
builder.Services.AddHostedService<AutoCheckInWorker>();
builder.Services.AddScoped<SharedStreaks>();
builder.Services.AddHttpClient<AiCoach>(client => client.Timeout = TimeSpan.FromSeconds(60));
builder.Services.AddHttpClient<TodoistImporter>(client => client.Timeout = TimeSpan.FromSeconds(30));
builder.Services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = TimeSpan.FromHours(2));

// Sign-in, sign-up and password-reset pages: 20 requests a minute per IP address, to slow down guessing.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("account", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
    options.AddPolicy("feeds", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1) }));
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
app.MapCarpeDiemApi();

// The browser extension, zipped on the fly from wwwroot/extension.
app.MapGet("/extension.zip", (IWebHostEnvironment env) =>
{
    var folder = Path.Combine(env.WebRootPath, "extension");
    var buffer = new MemoryStream();
    using (var zip = new System.IO.Compression.ZipArchive(buffer, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
    {
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(zip, file, Path.Combine("carpe-diem-extension", Path.GetRelativePath(folder, file)).Replace('\\', '/'));
        }
    }

    buffer.Position = 0;
    return Results.File(buffer, "application/zip", "carpe-diem-extension.zip");
});

// Backup download: the signed-in user's data as one JSON file.
app.MapGet("/export", async (IAccountDataService data, IClock clock) =>
    Results.File(await data.ExportAsync(), "application/json", $"carpe-diem-{clock.Today:yyyy-MM-dd}.json"))
    .RequireAuthorization();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
