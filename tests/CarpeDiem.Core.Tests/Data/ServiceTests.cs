using CarpeDiem.Core.Rules;
using CarpeDiem.Core.Abstractions;
using CarpeDiem.Core.Models;
using CarpeDiem.Core.Scheduling;
using CarpeDiem.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CarpeDiem.Core.Tests.Data;

internal sealed class FixedClock(DateTime localNow) : IClock
{
    public DateTime LocalNow { get; set; } = localNow;

    public TimeZoneInfo TimeZone => TimeZoneInfo.Utc;

    public DateTime UtcNow => DateTime.SpecifyKind(LocalNow, DateTimeKind.Utc);
}

internal sealed class TestUser(string id) : ICurrentUser
{
    public string UserId { get; set; } = id;

    public string? TimeZoneId => "UTC";
}

/// <summary>
/// A real database with the app's schema: in-memory SQLite by default, or a fresh PostgreSQL database
/// built from the migrations when <c>CARPE_TEST_POSTGRES</c> holds a server connection string (CI does this).
/// </summary>
public sealed class TestDatabase : IDisposable
{
    private readonly SqliteConnection? _sqlite;
    private readonly DbContextOptions<AppDbContext> _options;

    public TestDatabase()
    {
        var postgres = Environment.GetEnvironmentVariable("CARPE_TEST_POSTGRES");
        if (string.IsNullOrWhiteSpace(postgres))
        {
            _sqlite = new SqliteConnection("DataSource=:memory:");
            _sqlite.Open();
            _options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_sqlite).Options;
        }
        else
        {
            var builder = new Npgsql.NpgsqlConnectionStringBuilder(postgres) { Database = $"carpe_test_{Guid.NewGuid():N}" };
            _options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(builder.ConnectionString).Options;
        }

        Factory = new ContextFactory(_options);
        using var db = Factory.CreateDbContext();
        if (_sqlite is null)
        {
            db.Database.Migrate(); // exercises the real migrations
        }
        else
        {
            db.Database.EnsureCreated();
        }

        db.Users.AddRange(new AppUser { Id = "alice", UserName = "alice@example.com" }, new AppUser { Id = "bob", UserName = "bob@example.com" });
        db.SaveChanges();
    }

    public IDbContextFactory<AppDbContext> Factory { get; }

    public ChangeHub Hub { get; } = new();

    public void Dispose()
    {
        if (_sqlite is not null)
        {
            _sqlite.Dispose();
            return;
        }

        using var db = Factory.CreateDbContext();
        db.Database.EnsureDeleted();
    }

    private sealed class ContextFactory(DbContextOptions<AppDbContext> options) : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);
    }
}

public sealed class TaskServiceTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 6);

    private readonly TestDatabase _db = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 6, 10, 0, 0));
    private readonly TaskService _tasks;

    public TaskServiceTests() => _tasks = For("alice");

    private TaskService For(string user) => new(_db.Factory, new TestUser(user), _clock, _db.Hub);

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Completing_a_plain_task_closes_it_and_its_subtasks()
    {
        var parent = await _tasks.AddAsync(new TodoTask { Title = "Phase 2 report" });
        var child = await _tasks.AddAsync(new TodoTask { Title = "Write intro", ParentId = parent.Id });

        var next = await _tasks.CompleteAsync(parent.Id);

        Assert.Null(next);
        Assert.True((await _tasks.GetAsync(parent.Id))!.IsCompleted);
        Assert.True((await _tasks.GetAsync(child.Id))!.IsCompleted);
        Assert.Single(await _tasks.GetCompletionsAsync(_clock.UtcNow.AddHours(-1)));
    }

    [Fact]
    public async Task Completing_a_recurring_task_moves_it_forward()
    {
        var task = await _tasks.AddAsync(new TodoTask
        {
            Title = "Take out trash",
            DueDate = Today,
            Recurrence = Recurrence.OnDays(Weekdays.Tuesday | Weekdays.Friday),
        });

        var next = await _tasks.CompleteAsync(task.Id);

        Assert.Equal(new DateOnly(2026, 12, 8), next);
        var stored = (await _tasks.GetAsync(task.Id))!;
        Assert.False(stored.IsCompleted);
        Assert.Equal(next, stored.DueDate);
        Assert.Equal("W1:Tue,Fri", stored.Recurrence!.ToString());
    }

    [Fact]
    public async Task Overdue_recurring_task_skips_to_the_next_future_date()
    {
        var task = await _tasks.AddAsync(new TodoTask { Title = "Stretch", DueDate = Today.AddDays(-5), Recurrence = Recurrence.Daily });

        Assert.Equal(Today.AddDays(1), await _tasks.CompleteAsync(task.Id));
    }

    [Fact]
    public async Task Every_bang_counts_from_the_completion_date()
    {
        var rule = new Recurrence(Frequency.Daily, 3, FromCompletion: true);
        var task = await _tasks.AddAsync(new TodoTask { Title = "Water plants", DueDate = Today.AddDays(2), Recurrence = rule });

        Assert.Equal(Today.AddDays(3), await _tasks.CompleteAsync(task.Id));
    }

    [Fact]
    public async Task Reopen_undoes_the_completion_record()
    {
        var task = await _tasks.AddAsync(new TodoTask { Title = "Email TA" });
        await _tasks.CompleteAsync(task.Id);
        await _tasks.ReopenAsync(task.Id);

        Assert.False((await _tasks.GetAsync(task.Id))!.IsCompleted);
        Assert.Empty(await _tasks.GetCompletionsAsync(DateTime.UnixEpoch));
    }

    [Fact]
    public async Task Deleting_a_task_removes_nested_subtasks()
    {
        var parent = await _tasks.AddAsync(new TodoTask { Title = "Move" });
        var child = await _tasks.AddAsync(new TodoTask { Title = "Pack", ParentId = parent.Id });
        var grandchild = await _tasks.AddAsync(new TodoTask { Title = "Kitchen", ParentId = child.Id });

        await _tasks.DeleteAsync(parent.Id);

        Assert.Null(await _tasks.GetAsync(child.Id));
        Assert.Null(await _tasks.GetAsync(grandchild.Id));
    }

    [Fact]
    public async Task Deleting_a_project_moves_its_tasks_to_the_inbox()
    {
        var school = await _tasks.AddProjectAsync("School");
        var task = await _tasks.AddAsync(new TodoTask { Title = "Study", ProjectId = school.Id });

        await _tasks.DeleteProjectAsync(school.Id);

        Assert.Null((await _tasks.GetAsync(task.Id))!.ProjectId);
        Assert.Equal(1, (await _tasks.GetCountsAsync(Today)).Inbox);
    }

    [Fact]
    public async Task Query_sorts_by_date_then_time_then_priority()
    {
        await _tasks.AddAsync(new TodoTask { Title = "c", DueDate = Today, Priority = Priority.P4 });
        await _tasks.AddAsync(new TodoTask { Title = "b", DueDate = Today, Priority = Priority.P1 });
        await _tasks.AddAsync(new TodoTask { Title = "a", DueDate = Today, DueTime = new TimeOnly(9, 0) });
        await _tasks.AddAsync(new TodoTask { Title = "d", DueDate = Today.AddDays(1) });
        await _tasks.AddAsync(new TodoTask { Title = "e" });

        var titles = (await _tasks.QueryAsync(new TaskQuery())).Select(t => t.Title);

        Assert.Equal(new[] { "a", "b", "c", "d", "e" }, titles);
    }

    [Fact]
    public async Task Today_view_includes_overdue_tasks()
    {
        await _tasks.AddAsync(new TodoTask { Title = "late", DueDate = Today.AddDays(-2) });
        await _tasks.AddAsync(new TodoTask { Title = "now", DueDate = Today });
        await _tasks.AddAsync(new TodoTask { Title = "later", DueDate = Today.AddDays(2) });

        var titles = (await _tasks.QueryAsync(new TaskQuery { DueTo = Today })).Select(t => t.Title).ToList();

        Assert.Equal(new[] { "late", "now" }, titles);
        Assert.Equal(2, (await _tasks.GetCountsAsync(Today)).DueByToday);
    }

    [Fact]
    public async Task Labels_are_normalized_and_filterable()
    {
        var task = await _tasks.AddAsync(new TodoTask { Title = "x", Labels = ["@urgent", "Urgent", " school "] });

        Assert.Equal(new[] { "urgent", "school" }, task.Labels);
        Assert.Single(await _tasks.QueryAsync(new TaskQuery { Label = "SCHOOL" }));
        Assert.Equal(new[] { "school", "urgent" }, await _tasks.GetLabelsAsync());
    }

    [Fact]
    public async Task Users_never_see_each_others_tasks()
    {
        var mine = await _tasks.AddAsync(new TodoTask { Title = "Alice's secret" });
        var project = await _tasks.AddProjectAsync("Alice's project");
        var bob = For("bob");

        Assert.Null(await bob.GetAsync(mine.Id));
        Assert.Empty(await bob.QueryAsync(new TaskQuery()));
        Assert.Empty(await bob.GetProjectsAsync());
        await Assert.ThrowsAsync<KeyNotFoundException>(() => bob.CompleteAsync(mine.Id));
        await bob.DeleteAsync(mine.Id);
        Assert.NotNull(await _tasks.GetAsync(mine.Id));

        // Bob can't file a task into Alice's project either.
        var sneaky = await bob.AddAsync(new TodoTask { Title = "sneaky", ProjectId = project.Id });
        Assert.Null(sneaky.ProjectId);
    }

    [Fact]
    public async Task Changes_are_published_for_the_owner()
    {
        var published = new List<string>();
        _db.Hub.Changed += published.Add;

        await _tasks.AddAsync(new TodoTask { Title = "ping" });

        Assert.Equal(new[] { "alice" }, published);
    }
}

public sealed class HabitServiceTests : IDisposable
{
    private static readonly DateOnly Monday = new(2026, 11, 30);

    private readonly TestDatabase _db = new();
    private readonly FixedClock _clock = new(Monday.ToDateTime(new TimeOnly(8, 0)));
    private readonly HabitService _habits;

    public HabitServiceTests() => _habits = For("alice");

    private HabitService For(string user) => new(_db.Factory, new TestUser(user), _clock, _db.Hub);

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Check_ins_refresh_the_cached_streak()
    {
        var habit = await _habits.CreateAsync(new Habit { Name = "Read", StartDate = Monday });
        for (var i = 0; i < 3; i++)
        {
            await _habits.AddCheckInsAsync(habit.Id, Monday.AddDays(i), 1);
            _clock.LocalNow = _clock.LocalNow.AddDays(1); // live through each day
        }

        var stored = (await _habits.GetAsync(habit.Id))!;

        Assert.Equal(3, stored.CurrentStreak);
        Assert.Equal(3, stored.EffectiveStreak(Monday.AddDays(3)));
        Assert.Equal(0, stored.EffectiveStreak(Monday.AddDays(4))); // a day was missed
    }

    [Fact]
    public async Task Overview_counts_the_current_period_in_one_load()
    {
        var gym = await _habits.CreateAsync(new Habit { Name = "Gym", StartDate = Monday, Recurrence = Recurrence.Weekly, TimesPerPeriod = 3 });
        var read = await _habits.CreateAsync(new Habit { Name = "Read", StartDate = Monday });
        await _habits.AddCheckInsAsync(gym.Id, Monday, 1);
        await _habits.AddCheckInsAsync(gym.Id, Monday.AddDays(2), 1);
        await _habits.AddCheckInsAsync(read.Id, Monday.AddDays(3), 1);

        var overview = await _habits.GetOverviewAsync(Monday.AddDays(3));
        var gymStatus = overview.Single(o => o.Habit.Id == gym.Id);
        var readStatus = overview.Single(o => o.Habit.Id == read.Id);

        Assert.Equal(2, gymStatus.Status.Done);
        Assert.Equal(3, gymStatus.Status.Target);
        Assert.False(gymStatus.Status.IsComplete);
        Assert.Equal(2, gymStatus.Recent.Count);
        Assert.True(readStatus.Status.IsComplete);
        Assert.Equal(1, readStatus.TodayCount(Monday.AddDays(3)));
    }

    [Fact]
    public async Task Check_ins_never_go_negative_and_zero_removes_the_row()
    {
        var habit = await _habits.CreateAsync(new Habit { Name = "Meditate", StartDate = Monday });
        await _habits.AddCheckInsAsync(habit.Id, Monday, 1);
        await _habits.AddCheckInsAsync(habit.Id, Monday, -3);

        Assert.Empty(await _habits.GetEntriesAsync(habit.Id, Monday, Monday));
    }

    [Fact]
    public async Task Bulk_check_ins_recount_once()
    {
        var habit = await _habits.CreateAsync(new Habit { Name = "Read", StartDate = Monday.AddDays(-10) });
        var history = Enumerable.Range(1, 10).ToDictionary(i => Monday.AddDays(-i), _ => 1);

        await _habits.SetCheckInsAsync(habit.Id, history);

        Assert.Equal(10, (await _habits.GetAsync(habit.Id))!.CurrentStreak);
        Assert.Equal(10, (await _habits.GetSummaryAsync(habit.Id, Monday)).TotalCheckIns);
    }

    [Fact]
    public async Task Day_specific_habits_always_need_one_check_in()
    {
        var habit = await _habits.CreateAsync(new Habit
        {
            Name = "Gym",
            Recurrence = Recurrence.OnDays(Weekdays.Monday | Weekdays.Wednesday),
            TimesPerPeriod = 5,
        });

        Assert.Equal(1, habit.TimesPerPeriod);
        Assert.Equal(Monday, habit.StartDate);
    }

    [Fact]
    public async Task Users_never_see_each_others_habits()
    {
        var habit = await _habits.CreateAsync(new Habit { Name = "Alice's habit", StartDate = Monday });
        var bob = For("bob");

        Assert.Null(await bob.GetAsync(habit.Id));
        Assert.Empty(await bob.GetOverviewAsync(Monday));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => bob.AddCheckInsAsync(habit.Id, Monday, 1));
        Assert.Empty(await bob.GetEntriesAsync(habit.Id, Monday, Monday));
    }

    [Fact]
    public async Task Skipping_a_day_keeps_the_streak_and_shows_in_the_overview()
    {
        var habit = await _habits.CreateAsync(new Habit { Name = "Run", StartDate = Monday });
        await _habits.AddCheckInsAsync(habit.Id, Monday, 1);
        _clock.LocalNow = _clock.LocalNow.AddDays(1);
        await _habits.SetSkippedAsync(habit.Id, Monday.AddDays(1), true);

        var overview = Assert.Single(await _habits.GetOverviewAsync(Monday.AddDays(1)));
        Assert.True(overview.Status.Skipped);
        Assert.True(overview.IsSkipped(Monday.AddDays(1)));
        Assert.Equal(1, overview.Status.Streak);
        Assert.Equal(1, (await _habits.GetAsync(habit.Id))!.EffectiveStreak(Monday.AddDays(2)));
        Assert.Empty(await _habits.GetEntriesAsync(habit.Id, Monday.AddDays(1), Monday.AddDays(1)));

        // Checking in on a skipped day replaces the skip.
        await _habits.AddCheckInsAsync(habit.Id, Monday.AddDays(1), 1);
        Assert.Empty(await _habits.GetSkipsAsync(habit.Id, Monday, Monday.AddDays(1)));
        Assert.Equal(2, (await _habits.GetAsync(habit.Id))!.CurrentStreak);

        // Un-skipping an empty day removes the row entirely.
        await _habits.SetSkippedAsync(habit.Id, Monday.AddDays(1), true);
        await _habits.SetCheckInsAsync(habit.Id, Monday.AddDays(1), 0);
        await _habits.SetSkippedAsync(habit.Id, Monday.AddDays(1), false);
        await using var db = _db.Factory.CreateDbContext();
        Assert.Single(db.HabitEntries);
    }

    [Fact]
    public async Task Reorder_changes_the_list_order()
    {
        var a = await _habits.CreateAsync(new Habit { Name = "A", StartDate = Monday });
        var b = await _habits.CreateAsync(new Habit { Name = "B", StartDate = Monday });
        var c = await _habits.CreateAsync(new Habit { Name = "C", StartDate = Monday });

        await _habits.ReorderAsync([c.Id, a.Id, b.Id]);

        Assert.Equal(new[] { "C", "A", "B" }, (await _habits.GetHabitsAsync()).Select(h => h.Name));
    }

    [Fact]
    public async Task All_entries_load_in_one_call_and_skip_rows_are_excluded()
    {
        var a = await _habits.CreateAsync(new Habit { Name = "A", StartDate = Monday });
        var b = await _habits.CreateAsync(new Habit { Name = "B", StartDate = Monday });
        await _habits.AddCheckInsAsync(a.Id, Monday, 2);
        await _habits.SetSkippedAsync(b.Id, Monday, true);

        var all = await _habits.GetAllEntriesAsync(Monday, Monday);

        Assert.Equal(2, all[a.Id][Monday]);
        Assert.False(all.ContainsKey(b.Id));
    }

    [Fact]
    public async Task Deleting_a_habit_removes_its_history()
    {
        var habit = await _habits.CreateAsync(new Habit { Name = "Read", StartDate = Monday });
        await _habits.AddCheckInsAsync(habit.Id, Monday, 1);

        await _habits.DeleteAsync(habit.Id);

        await using var db = _db.Factory.CreateDbContext();
        Assert.Empty(db.HabitEntries);
    }
}

public sealed class AccountDataServiceTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 6);

    private readonly TestDatabase _db = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 6, 9, 0, 0));

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Backup_restores_into_another_account_with_fresh_ids()
    {
        var alice = new TestUser("alice");
        var habits = new HabitService(_db.Factory, alice, _clock, _db.Hub);
        var tasks = new TaskService(_db.Factory, alice, _clock, _db.Hub);

        var habit = await habits.CreateAsync(new Habit { Name = "Gym", Recurrence = Recurrence.OnDays(Weekdays.Monday | Weekdays.Thursday) });
        await habits.AddCheckInsAsync(habit.Id, new DateOnly(2026, 12, 3), 1);
        var project = await tasks.AddProjectAsync("School");
        var parent = await tasks.AddAsync(new TodoTask { Title = "Report", ProjectId = project.Id, Recurrence = new Recurrence(Frequency.Monthly), DueDate = Today });
        await tasks.AddAsync(new TodoTask { Title = "Intro", ParentId = parent.Id });

        var backup = await new AccountDataService(_db.Factory, alice, _db.Hub).ExportAsync();

        var bob = new TestUser("bob");
        await new AccountDataService(_db.Factory, bob, _db.Hub).ImportAsync(new MemoryStream(backup));

        var bobHabits = new HabitService(_db.Factory, bob, _clock, _db.Hub);
        var bobTasks = new TaskService(_db.Factory, bob, _clock, _db.Hub);
        var restoredHabit = Assert.Single(await bobHabits.GetHabitsAsync());
        var restoredTasks = await bobTasks.QueryAsync(new TaskQuery { IncludeSubtasks = true });
        var restoredParent = restoredTasks.Single(t => t.Title == "Report");
        var restoredChild = restoredTasks.Single(t => t.Title == "Intro");

        Assert.NotEqual(habit.Id, restoredHabit.Id);
        Assert.Equal("W1:Mon,Thu", restoredHabit.Recurrence.ToString());
        Assert.Single(await bobHabits.GetEntriesAsync(restoredHabit.Id, DateOnly.MinValue, DateOnly.MaxValue));
        Assert.Equal(restoredParent.Id, restoredChild.ParentId);
        Assert.Equal(Assert.Single(await bobTasks.GetProjectsAsync()).Id, restoredParent.ProjectId);

        // Alice's data is untouched.
        Assert.Single(await habits.GetHabitsAsync());
    }

    [Fact]
    public async Task Delete_all_only_touches_the_current_user()
    {
        var aliceHabits = new HabitService(_db.Factory, new TestUser("alice"), _clock, _db.Hub);
        var bobHabits = new HabitService(_db.Factory, new TestUser("bob"), _clock, _db.Hub);
        await aliceHabits.CreateAsync(new Habit { Name = "A" });
        await bobHabits.CreateAsync(new Habit { Name = "B" });

        var alice = new AccountDataService(_db.Factory, new TestUser("alice"), _db.Hub);
        await alice.DeleteAllAsync();

        Assert.True(await alice.IsEmptyAsync());
        Assert.Single(await bobHabits.GetHabitsAsync());
    }

    [Fact]
    public async Task Deleting_an_account_cascades_to_its_data()
    {
        var habits = new HabitService(_db.Factory, new TestUser("alice"), _clock, _db.Hub);
        var tasks = new TaskService(_db.Factory, new TestUser("alice"), _clock, _db.Hub);
        await habits.CreateAsync(new Habit { Name = "A" });
        await tasks.AddAsync(new TodoTask { Title = "T" });

        await using (var db = _db.Factory.CreateDbContext())
        {
            db.Users.Remove(await db.Users.SingleAsync(u => u.Id == "alice"));
            await db.SaveChangesAsync();
        }

        await using var check = _db.Factory.CreateDbContext();
        Assert.Empty(check.Habits);
        Assert.Empty(check.Tasks);
    }
}

public class DatabaseSetupTests
{
    [Fact]
    public void Supabase_style_links_become_npgsql_connection_strings()
    {
        var normalized = DatabaseSetup.NormalizePostgres(
            "postgresql://postgres.abcd:p%40ss@aws-0-ca-central-1.pooler.supabase.com:5432/postgres");

        var builder = new Npgsql.NpgsqlConnectionStringBuilder(normalized);
        Assert.Equal("aws-0-ca-central-1.pooler.supabase.com", builder.Host);
        Assert.Equal(5432, builder.Port);
        Assert.Equal("postgres", builder.Database);
        Assert.Equal("postgres.abcd", builder.Username);
        Assert.Equal("p@ss", builder.Password);
        Assert.Equal(Npgsql.SslMode.Require, builder.SslMode);
    }

    [Fact]
    public void Npgsql_connection_strings_pass_through()
    {
        const string connection = "Host=localhost;Database=carpe;Username=me;Password=pw";

        Assert.Equal(connection, DatabaseSetup.NormalizePostgres(connection));
        Assert.True(DatabaseSetup.IsSqlite("Data Source=carpe-diem.db"));
        Assert.False(DatabaseSetup.IsSqlite(connection));
    }
}

public sealed class ExtraServiceTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 7);

    private readonly TestDatabase _db = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 7, 15, 0, 0));
    private readonly TestUser _alice = new("alice");

    public void Dispose() => _db.Dispose();

    private HabitService Habits(TestUser? user = null) => new(_db.Factory, user ?? _alice, _clock, _db.Hub);

    private TaskService Tasks() => new(_db.Factory, _alice, _clock, _db.Hub);

    [Fact]
    public async Task Journal_saves_and_clears_entries()
    {
        var journal = new JournalService(_db.Factory, _alice, _db.Hub);

        await journal.SaveAsync(Today, 4, "  Good gym session  ");
        var entry = await journal.GetAsync(Today);
        Assert.Equal(4, entry!.Mood);
        Assert.Equal("Good gym session", entry.Note);

        await journal.SaveAsync(Today, 9, null); // invalid mood and no note: clears
        Assert.Null(await journal.GetAsync(Today));
    }

    [Fact]
    public async Task Completed_focus_session_checks_in_its_habit()
    {
        var habit = await Habits().CreateAsync(new Habit { Name = "Study", StartDate = Today });
        var focus = new FocusService(_db.Factory, _alice, _clock, Habits(), _db.Hub);

        var session = await focus.StartAsync("Study for SOEN 363", 50, habit.Id);
        Assert.NotNull(await focus.GetActiveAsync());

        await focus.FinishAsync(completed: true);

        Assert.Null(await focus.GetActiveAsync());
        Assert.Equal(1, (await Habits().GetEntriesAsync(habit.Id, Today, Today))[Today]);
        var stored = Assert.Single(await focus.GetSinceAsync(_clock.UtcNow.AddHours(-1)));
        Assert.Equal(session.Id, stored.Id);
        Assert.True(stored.Completed);
    }

    [Fact]
    public async Task Focus_session_that_runs_out_is_completed_automatically()
    {
        var habit = await Habits().CreateAsync(new Habit { Name = "Read", StartDate = Today });
        var focus = new FocusService(_db.Factory, _alice, _clock, Habits(), _db.Hub);
        await focus.StartAsync("Read", 25, habit.Id);

        _clock.LocalNow = _clock.LocalNow.AddMinutes(30);

        Assert.Null(await focus.GetActiveAsync());
        var session = Assert.Single(await focus.GetSinceAsync(DateTime.UnixEpoch));
        Assert.True(session.Completed);
        Assert.Equal(session.StartedAt.AddMinutes(25), session.EndedAt);
        Assert.Single(await Habits().GetEntriesAsync(habit.Id, Today, Today));
    }

    [Fact]
    public async Task Stopping_early_does_not_check_in()
    {
        var habit = await Habits().CreateAsync(new Habit { Name = "Read", StartDate = Today });
        var focus = new FocusService(_db.Factory, _alice, _clock, Habits(), _db.Hub);
        await focus.StartAsync("Read", 25, habit.Id);

        await focus.FinishAsync(completed: false);

        Assert.Empty(await Habits().GetEntriesAsync(habit.Id, Today, Today));
    }

    [Fact]
    public async Task Preferences_clean_up_sites_and_tokens_resolve_to_the_owner()
    {
        var prefs = new PreferencesService(_db.Factory, _alice, _db.Hub);
        var settings = await prefs.GetAsync();
        settings.BlockedSites = ["https://www.YouTube.com/watch?v=1", "reddit.com", "REDDIT.com", "not a site", ""];
        await prefs.SaveAsync(settings);

        Assert.Equal(new[] { "youtube.com", "reddit.com" }, (await prefs.GetAsync()).BlockedSites);

        var lookup = new AccountLookup(_db.Factory);
        var calendar = await prefs.ResetCalendarTokenAsync();
        var share = await prefs.SetSharingAsync(true);
        Assert.Equal("alice", (await lookup.FindByCalendarTokenAsync(calendar))!.UserId);
        Assert.Equal("alice", (await lookup.FindByShareTokenAsync(share!))!.UserId);

        await prefs.SetSharingAsync(false);
        Assert.Null(await lookup.FindByShareTokenAsync(share!));
        Assert.Null(await lookup.FindByCalendarTokenAsync("guess"));
    }

    [Fact]
    public async Task Calendars_are_saved_cleaned_and_migrated_from_the_old_single_link()
    {
        await using (var db = await _db.Factory.CreateDbContextAsync())
        {
            db.Preferences.Add(new UserPreferences { UserId = "alice", ExternalCalendarUrl = "https://example.com/old.ics" });
            await db.SaveChangesAsync();
        }

        var prefs = new PreferencesService(_db.Factory, _alice, _db.Hub);
        var settings = await prefs.GetAsync();
        var migrated = Assert.Single(settings.Calendars);
        Assert.Equal("https://example.com/old.ics", migrated.Url);

        settings.Calendars.Add(new CalendarLink("  Moodle  ", "https://moodle.example.com/export.ics", "not a colour"));
        settings.Calendars.Add(new CalendarLink("Duplicate", "https://EXAMPLE.com/old.ics", "#123456"));
        settings.Calendars.Add(new CalendarLink("Empty", "  ", "#123456"));
        await prefs.SaveAsync(settings);

        var saved = (await prefs.GetAsync()).Calendars;
        Assert.Equal(new[] { "Calendar", "Moodle" }, saved.Select(c => c.Name));
        Assert.Matches("^#[0-9a-f]{6}$", saved[1].Color);
    }

    [Fact]
    public async Task Friends_are_added_once_and_stay_private_to_their_owner()
    {
        var bobPrefs = new PreferencesService(_db.Factory, new TestUser("bob"), _db.Hub);
        var bobLink = await bobPrefs.SetSharingAsync(true);
        var friends = new FriendService(_db.Factory, _alice);

        Assert.Null(await friends.AddAsync("not a link", null));
        Assert.NotNull(await friends.AddAsync($"https://site.example/share/{bobLink}", null));
        Assert.Null(await friends.AddAsync(bobLink!, "Bobby")); // already there

        var bob = Assert.Single(await friends.ListAsync());
        await friends.RenameAsync(bob.Id, "  Bobby  ");
        Assert.Equal("Bobby", (await friends.ListAsync())[0].Nickname);
        Assert.Empty(await new FriendService(_db.Factory, new TestUser("bob")).ListAsync());

        await new FriendService(_db.Factory, new TestUser("bob")).RemoveAsync(bob.Id); // not bob's to remove
        Assert.Single(await friends.ListAsync());
        await friends.RemoveAsync(bob.Id);
        Assert.Empty(await friends.ListAsync());
    }

    [Fact]
    public async Task Filling_in_days_before_the_start_brings_over_an_existing_streak()
    {
        var chess = await Habits().CreateAsync(new Habit { Name = "Chess", StartDate = Today, Group = " Fun ", Unit = null });
        for (var i = 1; i <= 8; i++)
        {
            await Habits().AddCheckInsAsync(chess.Id, Today.AddDays(-i), 1);
        }

        var stored = await Habits().GetAsync(chess.Id);
        Assert.Equal(Today.AddDays(-8), stored!.StartDate);
        Assert.Equal("Fun", stored.Group);
        Assert.Equal(8, stored.CurrentStreak);

        await Habits().AddCheckInsAsync(chess.Id, Today, 1);
        Assert.Equal(9, (await Habits().GetAsync(chess.Id))!.CurrentStreak);
    }

    [Fact]
    public async Task Measured_habits_keep_their_unit_goal_and_step()
    {
        var water = await Habits().CreateAsync(new Habit { Name = "Water", StartDate = Today, Unit = "L", TimesPerPeriod = 2000, Step = 250 });
        await Habits().AddCheckInsAsync(water.Id, Today, 1500);
        var status = (await Habits().GetOverviewAsync(Today)).Single(o => o.Habit.Id == water.Id).Status;
        Assert.Equal(1500, status.Done);
        Assert.False(status.IsComplete);

        water.Step = 500;
        await Habits().UpdateAsync(water);
        await Habits().AddCheckInsAsync(water.Id, Today, 500);
        var stored = await Habits().GetAsync(water.Id);
        Assert.Equal(("L", 2000, 500), (stored!.Unit, stored.TimesPerPeriod, stored.Step));
        Assert.Equal(1, stored.CurrentStreak);
    }

    [Fact]
    public async Task Long_text_and_every_line_icon_save_without_errors()
    {
        // Postgres enforces column sizes (SQLite doesn't): "i:person-standing" once overflowed the icon column.
        var habit = await Habits().CreateAsync(new Habit
        {
            Name = new string('n', 400), Icon = "i:person-standing", Group = new string('g', 80), Unit = new string('u', 30),
            Description = new string('d', 3000), StartDate = Today,
        });
        Assert.Equal("i:person-standing", (await Habits().GetAsync(habit.Id))!.Icon);

        habit.Icon = "👨‍👩‍👧‍👦🏳️‍🌈🧑🏽‍💻👍🏽" + new string('x', 40);
        await Habits().UpdateAsync(habit);
        Assert.True((await Habits().GetAsync(habit.Id))!.Icon.Length <= HabitRules.MaxIcon);

        var task = await Tasks().AddAsync(new TodoTask { Title = new string('t', 900), Description = new string('d', 9000), Labels = [new string('l', 80)] });
        Assert.Equal(TaskRules.MaxTitle, (await Tasks().GetAsync(task.Id))!.Title.Length);
        var project = await Tasks().AddProjectAsync(new string('p', 300));
        Assert.Equal(TaskRules.MaxProjectName, project.Name.Length);
    }

    [Fact]
    public async Task Temporary_habits_save_their_end_date()
    {
        var study = await Habits().CreateAsync(new Habit { Name = "Study", StartDate = Today, EndDate = Today.AddDays(14) });
        study.EndDate = Today.AddDays(20);
        await Habits().UpdateAsync(study);
        Assert.Equal(Today.AddDays(20), (await Habits().GetAsync(study.Id))!.EndDate);
    }

    [Fact]
    public async Task Integration_keys_are_per_account_and_history_markers_survive_pruning()
    {
        var keys = new IntegrationKeyService(_db.Factory, _alice);
        Assert.False(await keys.HasAsync("hevy"));
        await keys.SetAsync("hevy", "encrypted-1");
        await keys.SetAsync("hevy", "encrypted-2");
        Assert.True(await keys.HasAsync("hevy"));
        Assert.False(await new IntegrationKeyService(_db.Factory, new TestUser("bob")).HasAsync("hevy"));

        var lookup = new AccountLookup(_db.Factory);
        Assert.Equal("encrypted-2", await lookup.IntegrationSecretAsync("alice", "hevy"));

        Assert.True(await lookup.TryMarkSentAsync("alice", "autoinit:habit:hevy:account"));
        Assert.True(await lookup.TryMarkSentAsync("alice", "auto:habit:20261201"));
        await lookup.PruneSentAsync(TimeSpan.FromDays(-1)); // prune everything older than tomorrow
        Assert.True(await lookup.IsMarkedAsync("alice", "autoinit:habit:hevy:account"));
        Assert.False(await lookup.IsMarkedAsync("alice", "auto:habit:20261201"));

        await keys.RemoveAsync("hevy");
        Assert.Null(await lookup.IntegrationSecretAsync("alice", "hevy"));
    }

    [Fact]
    public async Task Habits_linked_to_github_are_listed_for_automatic_check_ins()
    {
        await Habits().CreateAsync(new Habit { Name = "Code", StartDate = Today, AutoCheckIn = "github:@dc905" });
        await Habits().CreateAsync(new Habit { Name = "Gym", StartDate = Today });

        var auto = Assert.Single(await new AccountLookup(_db.Factory).AutoCheckInHabitsAsync());
        Assert.Equal("github:dc905", auto.Source);
        Assert.Equal("alice", auto.Account.UserId);
    }

    [Fact]
    public async Task Api_tokens_are_stored_hashed_and_can_be_revoked()
    {
        var tokens = new ApiTokenService(_db.Factory, _alice);
        var (token, secret) = await tokens.CreateAsync("Chrome on my laptop");
        var lookup = new AccountLookup(_db.Factory);

        Assert.StartsWith("cd_", secret);
        Assert.Equal("alice", (await lookup.FindByApiTokenAsync(secret))!.UserId);
        Assert.NotEqual(secret, (await tokens.ListAsync())[0].TokenHash);
        Assert.Null(await lookup.FindByApiTokenAsync(secret + "x"));

        await tokens.RevokeAsync(token.Id);
        Assert.Null(await lookup.FindByApiTokenAsync(secret));
    }

    [Fact]
    public async Task Notifications_are_marked_sent_once()
    {
        var lookup = new AccountLookup(_db.Factory);

        Assert.True(await lookup.TryMarkSentAsync("alice", "habit:1:2026-12-07"));
        Assert.False(await lookup.TryMarkSentAsync("alice", "habit:1:2026-12-07"));
        Assert.True(await lookup.TryMarkSentAsync("bob", "habit:1:2026-12-07"));
    }

    [Fact]
    public async Task Push_subscriptions_list_per_user_and_secrets_are_created_once()
    {
        var push = new PushSubscriptionService(_db.Factory, _alice);
        await push.SaveAsync("https://fcm.googleapis.com/fcm/send/abc", "key", "auth", "Chrome");
        await push.SaveAsync("https://fcm.googleapis.com/fcm/send/abc", "key2", "auth2", "Chrome");
        await Assert.ThrowsAsync<ArgumentException>(() => push.SaveAsync("http://insecure.example/x", "k", "a", null));

        var lookup = new AccountLookup(_db.Factory);
        Assert.Equal("key2", Assert.Single(await push.ListAsync()).P256dh);
        Assert.Equal("alice", Assert.Single(await lookup.UsersWithPushAsync()).UserId);

        var first = await lookup.GetOrAddSecretAsync("vapid", () => "one");
        var second = await lookup.GetOrAddSecretAsync("vapid", () => "two");
        Assert.Equal("one", first);
        Assert.Equal("one", second);
    }
}
