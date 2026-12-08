using CarpeDiem.Core.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.DependencyInjection;

namespace CarpeDiem.Data;

public static class DatabaseSetup
{
    /// <summary>
    /// Registers the database and the per-user data services.
    /// A connection string starting with <c>Data Source=</c> uses SQLite; anything else is treated as PostgreSQL.
    /// </summary>
    public static IServiceCollection AddCarpeDiemDatabase(this IServiceCollection services, string connectionString)
    {
        services.AddDbContextFactory<AppDbContext>(options => Configure(options, connectionString));
        services.AddSingleton<ChangeHub>();
        services.AddScoped<IHabitService, HabitService>();
        services.AddScoped<ITaskService, TaskService>();
        services.AddScoped<IAccountDataService, AccountDataService>();
        services.AddScoped<IJournalService, JournalService>();
        services.AddScoped<IFocusService, FocusService>();
        services.AddScoped<IPreferencesService, PreferencesService>();
        services.AddScoped<IApiTokenService, ApiTokenService>();
        services.AddScoped<IFriendService, FriendService>();
        services.AddScoped<IIntegrationKeyService, IntegrationKeyService>();
        services.AddScoped<IPushSubscriptionService, PushSubscriptionService>();
        services.AddScoped<IWeeklyReviewStore, WeeklyReviewStore>();
        services.AddSingleton<AccountLookup>();
        return services;
    }

    public static bool IsSqlite(string connectionString) =>
        connectionString.TrimStart().StartsWith("Data Source=", StringComparison.OrdinalIgnoreCase);

    public static void Configure(DbContextOptionsBuilder options, string connectionString)
    {
        if (IsSqlite(connectionString))
        {
            options.UseSqlite(connectionString);
        }
        else
        {
            options.UseNpgsql(NormalizePostgres(connectionString));
        }
    }

    /// <summary>
    /// Accepts both Npgsql's <c>Host=…;Username=…</c> format and the <c>postgresql://user:pass@host:port/db</c>
    /// links that Supabase and most hosts hand out.
    /// </summary>
    public static string NormalizePostgres(string connectionString)
    {
        var value = connectionString.Trim();
        if (!value.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) &&
            !value.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            return value;
        }

        var uri = new Uri(value);
        var credentials = uri.UserInfo.Split(':', 2);
        var builder = new Npgsql.NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.IsDefaultPort || uri.Port <= 0 ? 5432 : uri.Port,
            Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')) is { Length: > 0 } db ? db : "postgres",
            Username = Uri.UnescapeDataString(credentials[0]),
            Password = credentials.Length > 1 ? Uri.UnescapeDataString(credentials[1]) : null,
            SslMode = Npgsql.SslMode.Require,
        };

        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            if (parts.Length == 2 && parts[0].Equals("sslmode", StringComparison.OrdinalIgnoreCase) &&
                Enum.TryParse<Npgsql.SslMode>(parts[1].Replace("-", string.Empty), ignoreCase: true, out var mode))
            {
                builder.SslMode = mode;
            }
        }

        return builder.ConnectionString;
    }

    /// <summary>
    /// Brings the database schema up to date on startup: PostgreSQL runs migrations;
    /// the local SQLite development database is simply created if it doesn't exist.
    /// </summary>
    public static async Task InitializeDatabaseAsync(this IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
        await using var db = await factory.CreateDbContextAsync();

        if (db.Database.IsNpgsql() && db.Database.GetMigrations().Any())
        {
            await db.Database.MigrateAsync();
        }
        else
        {
            await db.Database.EnsureCreatedAsync();
        }
    }
}

/// <summary>Used by <c>dotnet ef migrations add</c>; migrations target PostgreSQL. No connection is opened.</summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=carpe_diem;Username=postgres;Password=postgres")
            .Options;
        return new AppDbContext(options);
    }
}
