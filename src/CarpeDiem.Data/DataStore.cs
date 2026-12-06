using System.Text.Json;
using System.Text.Json.Serialization;
using CarpeDiem.Core.Abstractions;
using CarpeDiem.Core.Models;

namespace CarpeDiem.Data;

/// <summary>
/// The whole dataset kept in memory, with a JSON snapshot on disk.
/// </summary>
/// <remarks>
/// <para>
/// A personal habit tracker holds at most a few thousand records, so keeping everything in indexed
/// dictionaries makes every read a memory lookup. Writes mark the store dirty and a debounced timer
/// writes one snapshot shortly after a burst of changes (e.g. tapping a habit five times), instead of
/// hitting the disk on every click. Snapshots are written to a temp file and atomically moved into place,
/// so a crash mid-write can never corrupt the data file.
/// </para>
/// <para>All access goes through <see cref="Read{T}"/> and <see cref="Write{T}"/>, which serialize access with a lock.</para>
/// </remarks>
public sealed class DataStore : IChangeNotifier, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly object _gate = new();
    private readonly object _fileGate = new();
    private readonly string? _path;
    private readonly TimeSpan _saveDelay;
    private readonly Timer _saveTimer;
    private bool _dirty;
    private bool _disposed;

    internal Dictionary<Guid, Habit> Habits { get; } = [];

    /// <summary>Check-ins per habit, sorted by date for fast range scans.</summary>
    internal Dictionary<Guid, SortedDictionary<DateOnly, int>> Entries { get; } = [];

    internal Dictionary<Guid, TodoTask> Tasks { get; } = [];

    internal Dictionary<Guid, Project> Projects { get; } = [];

    internal List<TaskCompletion> Completions { get; } = [];

    /// <param name="path">Where to keep the JSON file; <c>null</c> keeps data in memory only (tests).</param>
    /// <param name="saveDelay">How long to wait after a change before writing the snapshot.</param>
    public DataStore(string? path, TimeSpan? saveDelay = null)
    {
        _path = path;
        _saveDelay = saveDelay ?? TimeSpan.FromMilliseconds(400);
        _saveTimer = new Timer(_ => Flush(), null, Timeout.Infinite, Timeout.Infinite);
        Load();
    }

    public event Action? Changed;

    /// <summary>Path of the data file, if any.</summary>
    public string? FilePath => _path;

    public T Read<T>(Func<DataStore, T> read)
    {
        lock (_gate)
        {
            return read(this);
        }
    }

    public T Write<T>(Func<DataStore, T> write)
    {
        T result;
        lock (_gate)
        {
            result = write(this);
            MarkDirty();
        }

        Changed?.Invoke();
        return result;
    }

    public void Write(Action<DataStore> write) => Write(s =>
    {
        write(s);
        return true;
    });

    /// <summary>Writes pending changes to disk right away.</summary>
    public void Flush()
    {
        if (_path is null)
        {
            return;
        }

        byte[] bytes;
        lock (_gate)
        {
            if (!_dirty)
            {
                return;
            }

            bytes = JsonSerializer.SerializeToUtf8Bytes(CreateSnapshot(), JsonOptions);
            _dirty = false;
        }

        lock (_fileGate)
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(_path));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var temp = _path + ".tmp";
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, _path, overwrite: true);
        }
    }

    /// <summary>Exports everything as JSON (used for backups / downloads).</summary>
    public byte[] Export() => Read(s => JsonSerializer.SerializeToUtf8Bytes(s.CreateSnapshot(), JsonOptions));

    /// <summary>Replaces all data with a previously exported snapshot.</summary>
    public void Import(Stream json)
    {
        var snapshot = JsonSerializer.Deserialize<Snapshot>(json, JsonOptions)
            ?? throw new InvalidDataException("The file doesn't contain Carpe Diem data.");
        Write(s => s.Apply(snapshot));
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _saveTimer.Dispose();
        Flush();
    }

    private void MarkDirty()
    {
        _dirty = true;
        if (_path is not null && !_disposed)
        {
            _saveTimer.Change(_saveDelay, Timeout.InfiniteTimeSpan);
        }
    }

    private void Load()
    {
        if (_path is null || !File.Exists(_path))
        {
            return;
        }

        try
        {
            using var stream = File.OpenRead(_path);
            var snapshot = JsonSerializer.Deserialize<Snapshot>(stream, JsonOptions);
            if (snapshot is not null)
            {
                Apply(snapshot);
            }
        }
        catch (JsonException)
        {
            // Keep the unreadable file for manual recovery and start fresh rather than crash on startup.
            File.Move(_path, $"{_path}.unreadable-{DateTime.UtcNow:yyyyMMddHHmmss}", overwrite: false);
        }
    }

    private void Apply(Snapshot snapshot)
    {
        Habits.Clear();
        Entries.Clear();
        Tasks.Clear();
        Projects.Clear();
        Completions.Clear();

        foreach (var habit in snapshot.Habits)
        {
            Habits[habit.Id] = habit;
        }

        foreach (var entry in snapshot.Entries)
        {
            if (!Habits.ContainsKey(entry.HabitId) || entry.Count <= 0)
            {
                continue;
            }

            if (!Entries.TryGetValue(entry.HabitId, out var days))
            {
                Entries[entry.HabitId] = days = [];
            }

            days[entry.Date] = days.GetValueOrDefault(entry.Date) + entry.Count;
        }

        foreach (var project in snapshot.Projects)
        {
            Projects[project.Id] = project;
        }

        foreach (var task in snapshot.Tasks)
        {
            Tasks[task.Id] = task;
        }

        Completions.AddRange(snapshot.Completions.OrderBy(c => c.CompletedAt));
    }

    private Snapshot CreateSnapshot() => new()
    {
        Habits = [.. Habits.Values.OrderBy(h => h.Order)],
        Entries = [.. Entries.SelectMany(e => e.Value.Select(d => new HabitEntry(e.Key, d.Key, d.Value)))],
        Projects = [.. Projects.Values.OrderBy(p => p.Order)],
        Tasks = [.. Tasks.Values.OrderBy(t => t.CreatedAt)],
        Completions = [.. Completions],
    };

    private sealed class Snapshot
    {
        public int Version { get; set; } = 1;

        public List<Habit> Habits { get; set; } = [];

        public List<HabitEntry> Entries { get; set; } = [];

        public List<Project> Projects { get; set; } = [];

        public List<TodoTask> Tasks { get; set; } = [];

        public List<TaskCompletion> Completions { get; set; } = [];
    }
}
