using CarpeDiem.Core.Abstractions;
using CarpeDiem.Data;
using CarpeDiem.Web.Components;
using CarpeDiem.Web.Services;

var builder = WebApplication.CreateBuilder(args);

var options = builder.Configuration.GetSection("CarpeDiem");
var dataPath = options["DataPath"] is { Length: > 0 } configured
    ? Path.GetFullPath(configured, builder.Environment.ContentRootPath)
    : Path.Combine(builder.Environment.ContentRootPath, "data", "carpe-diem.json");

builder.Services.AddSingleton(_ => new DataStore(dataPath));
builder.Services.AddSingleton<IChangeNotifier>(sp => sp.GetRequiredService<DataStore>());
builder.Services.AddSingleton<IClock>(_ => ZonedClock.FromId(options["TimeZone"]));
builder.Services.AddSingleton<IHabitService, HabitService>();
builder.Services.AddSingleton<ITaskService, TaskService>();
builder.Services.AddScoped<TaskEditorState>();
builder.Services.AddScoped<HabitEditorState>();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseAntiforgery();

// Backup download: the whole dataset as one JSON file.
app.MapGet("/export", (DataStore store, IClock clock) =>
    Results.File(store.Export(), "application/json", $"carpe-diem-{clock.Today:yyyy-MM-dd}.json"));

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
