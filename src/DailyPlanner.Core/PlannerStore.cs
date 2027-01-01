using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace DailyPlanner.Core;

public sealed class PlannerStore
{
    private readonly string _connectionString;
    private readonly Func<DateTimeOffset> _clock;

    public PlannerStore(string dbPath, Func<DateTimeOffset>? clock = null)
    {
        var fullPath = Path.GetFullPath(dbPath);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = fullPath, ForeignKeys = true }.ToString();
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        Initialize();
    }

    private string Now() => _clock().UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
    private static string Iso(DateOnly date) => ImportRules.FormatDate(date);

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    private void Initialize()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS tasks (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                date TEXT NOT NULL,
                title TEXT NOT NULL,
                done INTEGER NOT NULL DEFAULT 0,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_tasks_date ON tasks(date);

            CREATE TABLE IF NOT EXISTS habits (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                name TEXT NOT NULL UNIQUE COLLATE NOCASE,
                created_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS habit_logs (
                habit_id INTEGER NOT NULL REFERENCES habits(id) ON DELETE CASCADE,
                date TEXT NOT NULL,
                PRIMARY KEY (habit_id, date)
            );
            CREATE INDEX IF NOT EXISTS ix_habit_logs_date ON habit_logs(date);

            CREATE TABLE IF NOT EXISTS sleep_logs (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                date TEXT NOT NULL,
                duration_minutes INTEGER NOT NULL,
                awake_minutes INTEGER,
                core_minutes INTEGER,
                rem_minutes INTEGER,
                deep_minutes INTEGER,
                source TEXT NOT NULL,
                imported_at TEXT NOT NULL,
                UNIQUE(date, source)
            );
            CREATE INDEX IF NOT EXISTS ix_sleep_logs_date ON sleep_logs(date);

            CREATE TABLE IF NOT EXISTS health_logs (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                date TEXT NOT NULL,
                steps INTEGER,
                water_ml INTEGER,
                active_minutes INTEGER,
                resting_hr INTEGER,
                weight_kg REAL,
                source TEXT NOT NULL,
                imported_at TEXT NOT NULL,
                UNIQUE(date, source)
            );
            CREATE INDEX IF NOT EXISTS ix_health_logs_date ON health_logs(date);

            CREATE TABLE IF NOT EXISTS checkins (
                date TEXT PRIMARY KEY,
                mood INTEGER NOT NULL,
                energy INTEGER NOT NULL,
                stress INTEGER NOT NULL,
                reflection TEXT,
                updated_at TEXT NOT NULL,
                motivation INTEGER,
                calmness INTEGER,
                emotions TEXT,
                gratitude TEXT
            );

            CREATE TABLE IF NOT EXISTS journal_entries (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                date TEXT NOT NULL,
                title TEXT NOT NULL DEFAULT '',
                body TEXT NOT NULL,
                mood INTEGER,
                tags TEXT NOT NULL DEFAULT '',
                prompt TEXT,
                created_at TEXT NOT NULL,
                updated_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_journal_entries_date ON journal_entries(date);

            CREATE TABLE IF NOT EXISTS life_area_snapshots (
                date TEXT PRIMARY KEY,
                scores TEXT NOT NULL,
                updated_at TEXT NOT NULL
            );
            """;
        command.ExecuteNonQuery();

        // Migration für bestehende Datenbanken der früheren Versionen.
        EnsureColumn(connection, "checkins", "motivation", "INTEGER");
        EnsureColumn(connection, "checkins", "calmness", "INTEGER");
        EnsureColumn(connection, "checkins", "emotions", "TEXT");
        EnsureColumn(connection, "checkins", "gratitude", "TEXT");
    }

    private static void EnsureColumn(SqliteConnection connection, string table, string column, string definition)
    {
        using (var info = connection.CreateCommand())
        {
            info.CommandText = $"PRAGMA table_info({table})";
            using var reader = info.ExecuteReader();
            while (reader.Read())
                if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase)) return;
        }

        using var alter = connection.CreateCommand();
        alter.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {definition}";
        alter.ExecuteNonQuery();
    }

    // ---------- Aufgaben ----------

    private static List<DayTask> ReadTasks(SqliteConnection connection, string where, Action<SqliteCommand>? bind)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, date, title, done FROM tasks " + where + " ORDER BY date, id";
        bind?.Invoke(command);
        using var reader = command.ExecuteReader();
        var tasks = new List<DayTask>();
        while (reader.Read())
            tasks.Add(new DayTask(reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetInt64(3) != 0));
        return tasks;
    }

    public IReadOnlyList<DayTask> GetTasks(DateOnly date)
    {
        using var connection = Open();
        return ReadTasks(connection, "WHERE date = @date", command => command.Parameters.AddWithValue("@date", Iso(date)));
    }

    public IReadOnlyList<DayTask> GetTasksBetween(DateOnly from, DateOnly to)
    {
        using var connection = Open();
        return ReadTasks(connection, "WHERE date BETWEEN @from AND @to", command =>
        {
            command.Parameters.AddWithValue("@from", Iso(from));
            command.Parameters.AddWithValue("@to", Iso(to));
        });
    }

    public DayTask AddTask(DateOnly date, string title)
    {
        var text = title.Trim();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO tasks(date, title, done, created_at) VALUES (@date, @title, 0, @now) RETURNING id";
        command.Parameters.AddWithValue("@date", Iso(date));
        command.Parameters.AddWithValue("@title", text);
        command.Parameters.AddWithValue("@now", Now());
        var id = (long)(command.ExecuteScalar() ?? 0L);
        return new DayTask(id, Iso(date), text, false);
    }

    public DayTask? SetTaskDone(long id, bool done)
    {
        using var connection = Open();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "UPDATE tasks SET done = @done WHERE id = @id";
            command.Parameters.AddWithValue("@done", done ? 1 : 0);
            command.Parameters.AddWithValue("@id", id);
            if (command.ExecuteNonQuery() == 0) return null;
        }

        using var select = connection.CreateCommand();
        select.CommandText = "SELECT id, date, title, done FROM tasks WHERE id = @id";
        select.Parameters.AddWithValue("@id", id);
        using var reader = select.ExecuteReader();
        return reader.Read() ? new DayTask(reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetInt64(3) != 0) : null;
    }

    public bool DeleteTask(long id)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM tasks WHERE id = @id";
        command.Parameters.AddWithValue("@id", id);
        return command.ExecuteNonQuery() > 0;
    }

    // ---------- Gewohnheiten ----------

    private static Habit ReadHabit(SqliteDataReader reader) => new(reader.GetInt64(0), reader.GetString(1));

    public IReadOnlyList<Habit> GetHabits()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, name FROM habits ORDER BY id";
        using var reader = command.ExecuteReader();
        var habits = new List<Habit>();
        while (reader.Read()) habits.Add(ReadHabit(reader));
        return habits;
    }

    public Habit AddHabit(string name)
    {
        var text = name.Trim();
        using var connection = Open();
        using (var check = connection.CreateCommand())
        {
            check.CommandText = "SELECT 1 FROM habits WHERE name = @name";
            check.Parameters.AddWithValue("@name", text);
            if (check.ExecuteScalar() is not null) throw new InvalidOperationException("Diese Box gibt es bereits.");
        }

        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO habits(name, created_at) VALUES (@name, @now) RETURNING id";
        command.Parameters.AddWithValue("@name", text);
        command.Parameters.AddWithValue("@now", Now());
        var id = (long)(command.ExecuteScalar() ?? 0L);
        return new Habit(id, text);
    }

    public bool DeleteHabit(long id)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM habits WHERE id = @id";
        command.Parameters.AddWithValue("@id", id);
        return command.ExecuteNonQuery() > 0;
    }

    public IReadOnlyList<HabitDay> GetHabitDays(DateOnly date)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT h.id, h.name, EXISTS(SELECT 1 FROM habit_logs l WHERE l.habit_id = h.id AND l.date = @date)
            FROM habits h ORDER BY h.id
            """;
        command.Parameters.AddWithValue("@date", Iso(date));
        using var reader = command.ExecuteReader();
        var result = new List<HabitDay>();
        while (reader.Read()) result.Add(new HabitDay(reader.GetInt64(0), reader.GetString(1), reader.GetInt64(2) != 0));
        return result;
    }

    public bool SetHabitLog(long habitId, DateOnly date, bool done)
    {
        using var connection = Open();
        using (var exists = connection.CreateCommand())
        {
            exists.CommandText = "SELECT 1 FROM habits WHERE id = @id";
            exists.Parameters.AddWithValue("@id", habitId);
            if (exists.ExecuteScalar() is null) return false;
        }

        using var command = connection.CreateCommand();
        command.CommandText = done
            ? "INSERT OR IGNORE INTO habit_logs(habit_id, date) VALUES (@id, @date)"
            : "DELETE FROM habit_logs WHERE habit_id = @id AND date = @date";
        command.Parameters.AddWithValue("@id", habitId);
        command.Parameters.AddWithValue("@date", Iso(date));
        command.ExecuteNonQuery();
        return true;
    }

    public IReadOnlyDictionary<long, HashSet<DateOnly>> GetAllHabitLogDates()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT habit_id, date FROM habit_logs";
        using var reader = command.ExecuteReader();
        var result = new Dictionary<long, HashSet<DateOnly>>();
        while (reader.Read())
        {
            var habitId = reader.GetInt64(0);
            if (!result.TryGetValue(habitId, out var dates))
            {
                dates = new HashSet<DateOnly>();
                result[habitId] = dates;
            }

            if (ImportRules.TryParseDate(reader.GetString(1), out var date)) dates.Add(date);
        }

        return result;
    }

    // ---------- Schlaf ----------

    private static SleepLog ReadSleepLog(SqliteDataReader reader) => new(
        reader.GetString(0),
        reader.GetInt32(1),
        reader.IsDBNull(2) ? null : reader.GetInt32(2),
        reader.IsDBNull(3) ? null : reader.GetInt32(3),
        reader.IsDBNull(4) ? null : reader.GetInt32(4),
        reader.IsDBNull(5) ? null : reader.GetInt32(5),
        reader.GetString(6),
        reader.GetString(7));

    private static List<SleepLog> ReadSleepLogs(SqliteConnection connection, string where, Action<SqliteCommand>? bind)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT date, duration_minutes, awake_minutes, core_minutes, rem_minutes, deep_minutes, source, imported_at FROM sleep_logs " + where + " ORDER BY date, imported_at";
        bind?.Invoke(command);
        using var reader = command.ExecuteReader();
        var logs = new List<SleepLog>();
        while (reader.Read()) logs.Add(ReadSleepLog(reader));
        return logs;
    }

    public SleepUpsert UpsertSleep(ValidatedSleep sleep)
    {
        var now = Now();
        using var connection = Open();
        bool updated;
        using (var check = connection.CreateCommand())
        {
            check.CommandText = "SELECT 1 FROM sleep_logs WHERE date = @date AND source = @source";
            check.Parameters.AddWithValue("@date", sleep.Date);
            check.Parameters.AddWithValue("@source", sleep.Source);
            updated = check.ExecuteScalar() is not null;
        }

        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                INSERT INTO sleep_logs(date, duration_minutes, awake_minutes, core_minutes, rem_minutes, deep_minutes, source, imported_at)
                VALUES (@date, @duration, @awake, @core, @rem, @deep, @source, @now)
                ON CONFLICT(date, source) DO UPDATE SET
                    duration_minutes = excluded.duration_minutes,
                    awake_minutes = excluded.awake_minutes,
                    core_minutes = excluded.core_minutes,
                    rem_minutes = excluded.rem_minutes,
                    deep_minutes = excluded.deep_minutes,
                    imported_at = excluded.imported_at
                """;
            command.Parameters.AddWithValue("@date", sleep.Date);
            command.Parameters.AddWithValue("@duration", sleep.DurationMinutes);
            command.Parameters.AddWithValue("@awake", (object?)sleep.AwakeMinutes ?? DBNull.Value);
            command.Parameters.AddWithValue("@core", (object?)sleep.CoreMinutes ?? DBNull.Value);
            command.Parameters.AddWithValue("@rem", (object?)sleep.RemMinutes ?? DBNull.Value);
            command.Parameters.AddWithValue("@deep", (object?)sleep.DeepMinutes ?? DBNull.Value);
            command.Parameters.AddWithValue("@source", sleep.Source);
            command.Parameters.AddWithValue("@now", now);
            command.ExecuteNonQuery();
        }

        return new SleepUpsert(new SleepLog(sleep.Date, sleep.DurationMinutes, sleep.AwakeMinutes, sleep.CoreMinutes, sleep.RemMinutes, sleep.DeepMinutes, sleep.Source, now), updated);
    }

    public IReadOnlyList<SleepLog> GetSleepLogs(DateOnly date)
    {
        using var connection = Open();
        return ReadSleepLogs(connection, "WHERE date = @date", command => command.Parameters.AddWithValue("@date", Iso(date)));
    }

    public IReadOnlyList<SleepLog> GetSleepLogsBetween(DateOnly from, DateOnly to)
    {
        using var connection = Open();
        return ReadSleepLogs(connection, "WHERE date BETWEEN @from AND @to", command =>
        {
            command.Parameters.AddWithValue("@from", Iso(from));
            command.Parameters.AddWithValue("@to", Iso(to));
        });
    }

    // ---------- Health ----------

    private static HealthLog ReadHealthLog(SqliteDataReader reader) => new(
        reader.GetString(0),
        reader.IsDBNull(1) ? null : reader.GetInt32(1),
        reader.IsDBNull(2) ? null : reader.GetInt32(2),
        reader.IsDBNull(3) ? null : reader.GetInt32(3),
        reader.IsDBNull(4) ? null : reader.GetInt32(4),
        reader.IsDBNull(5) ? null : reader.GetDouble(5),
        reader.GetString(6),
        reader.GetString(7));

    private static List<HealthLog> ReadHealthLogs(SqliteConnection connection, string where, Action<SqliteCommand>? bind)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT date, steps, water_ml, active_minutes, resting_hr, weight_kg, source, imported_at FROM health_logs " + where + " ORDER BY date, imported_at";
        bind?.Invoke(command);
        using var reader = command.ExecuteReader();
        var logs = new List<HealthLog>();
        while (reader.Read()) logs.Add(ReadHealthLog(reader));
        return logs;
    }

    public HealthUpsert UpsertHealth(ValidatedHealth health)
    {
        var now = Now();
        var weight = health.WeightKg is double value ? Math.Round(value, 1, MidpointRounding.AwayFromZero) : (double?)null;
        using var connection = Open();
        bool updated;
        using (var check = connection.CreateCommand())
        {
            check.CommandText = "SELECT 1 FROM health_logs WHERE date = @date AND source = @source";
            check.Parameters.AddWithValue("@date", health.Date);
            check.Parameters.AddWithValue("@source", health.Source);
            updated = check.ExecuteScalar() is not null;
        }

        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                INSERT INTO health_logs(date, steps, water_ml, active_minutes, resting_hr, weight_kg, source, imported_at)
                VALUES (@date, @steps, @water, @active, @rhr, @weight, @source, @now)
                ON CONFLICT(date, source) DO UPDATE SET
                    steps = excluded.steps,
                    water_ml = excluded.water_ml,
                    active_minutes = excluded.active_minutes,
                    resting_hr = excluded.resting_hr,
                    weight_kg = excluded.weight_kg,
                    imported_at = excluded.imported_at
                """;
            command.Parameters.AddWithValue("@date", health.Date);
            command.Parameters.AddWithValue("@steps", (object?)health.Steps ?? DBNull.Value);
            command.Parameters.AddWithValue("@water", (object?)health.WaterMl ?? DBNull.Value);
            command.Parameters.AddWithValue("@active", (object?)health.ActiveMinutes ?? DBNull.Value);
            command.Parameters.AddWithValue("@rhr", (object?)health.RestingHr ?? DBNull.Value);
            command.Parameters.AddWithValue("@weight", (object?)weight ?? DBNull.Value);
            command.Parameters.AddWithValue("@source", health.Source);
            command.Parameters.AddWithValue("@now", now);
            command.ExecuteNonQuery();
        }

        return new HealthUpsert(new HealthLog(health.Date, health.Steps, health.WaterMl, health.ActiveMinutes, health.RestingHr, weight, health.Source, now), updated);
    }

    /// <summary>Manuelle Eingaben werden in die Quelle "manual" gemischt; nicht übergebene Felder bleiben erhalten.</summary>
    public void MergeManualHealth(DateOnly date, int? steps, int? waterMl, int? activeMinutes, int? restingHr, double? weightKg)
    {
        var weight = weightKg is double value ? Math.Round(value, 1, MidpointRounding.AwayFromZero) : (double?)null;
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO health_logs(date, steps, water_ml, active_minutes, resting_hr, weight_kg, source, imported_at)
            VALUES (@date, @steps, @water, @active, @rhr, @weight, 'manual', @now)
            ON CONFLICT(date, source) DO UPDATE SET
                steps = COALESCE(excluded.steps, steps),
                water_ml = COALESCE(excluded.water_ml, water_ml),
                active_minutes = COALESCE(excluded.active_minutes, active_minutes),
                resting_hr = COALESCE(excluded.resting_hr, resting_hr),
                weight_kg = COALESCE(excluded.weight_kg, weight_kg),
                imported_at = excluded.imported_at
            """;
        command.Parameters.AddWithValue("@date", Iso(date));
        command.Parameters.AddWithValue("@steps", (object?)steps ?? DBNull.Value);
        command.Parameters.AddWithValue("@water", (object?)waterMl ?? DBNull.Value);
        command.Parameters.AddWithValue("@active", (object?)activeMinutes ?? DBNull.Value);
        command.Parameters.AddWithValue("@rhr", (object?)restingHr ?? DBNull.Value);
        command.Parameters.AddWithValue("@weight", (object?)weight ?? DBNull.Value);
        command.Parameters.AddWithValue("@now", Now());
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<HealthLog> GetHealthLogs(DateOnly date)
    {
        using var connection = Open();
        return ReadHealthLogs(connection, "WHERE date = @date", command => command.Parameters.AddWithValue("@date", Iso(date)));
    }

    public IReadOnlyList<HealthLog> GetHealthLogsBetween(DateOnly from, DateOnly to)
    {
        using var connection = Open();
        return ReadHealthLogs(connection, "WHERE date BETWEEN @from AND @to", command =>
        {
            command.Parameters.AddWithValue("@from", Iso(from));
            command.Parameters.AddWithValue("@to", Iso(to));
        });
    }

    public HealthDay GetEffectiveHealth(DateOnly date) => PlannerStats.EffectiveHealth(date, GetHealthLogs(date));

    // ---------- Check-ins ----------

    private static IReadOnlyList<string> ParseCsv(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? Array.Empty<string>()
            : value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal).ToList();

    private static List<Checkin> ReadCheckins(SqliteConnection connection, string where, Action<SqliteCommand>? bind)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT date, mood, energy, stress, reflection, updated_at, motivation, calmness, emotions, gratitude FROM checkins " + where + " ORDER BY date";
        bind?.Invoke(command);
        using var reader = command.ExecuteReader();
        var checkins = new List<Checkin>();
        while (reader.Read())
        {
            checkins.Add(new Checkin(
                reader.GetString(0),
                reader.GetInt32(1),
                reader.GetInt32(2),
                reader.GetInt32(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetInt32(6),
                reader.IsDBNull(7) ? null : reader.GetInt32(7),
                reader.IsDBNull(8) ? Array.Empty<string>() : ParseCsv(reader.GetString(8)),
                reader.IsDBNull(9) ? null : reader.GetString(9)));
        }
        return checkins;
    }

    public Checkin SaveCheckin(DateOnly date, int mood, int energy, int stress, string? reflection, int? motivation = null, int? calmness = null, IEnumerable<string>? emotions = null, string? gratitude = null)
    {
        var text = string.IsNullOrWhiteSpace(reflection) ? null : reflection.Trim();
        var thanks = string.IsNullOrWhiteSpace(gratitude) ? null : gratitude.Trim();
        var emotionList = (emotions ?? Array.Empty<string>())
            .Select(value => (value ?? string.Empty).Trim())
            .Where(value => value.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var now = Now();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO checkins(date, mood, energy, stress, reflection, updated_at, motivation, calmness, emotions, gratitude)
            VALUES (@date, @mood, @energy, @stress, @reflection, @now, @motivation, @calmness, @emotions, @gratitude)
            ON CONFLICT(date) DO UPDATE SET
                mood = excluded.mood,
                energy = excluded.energy,
                stress = excluded.stress,
                reflection = excluded.reflection,
                updated_at = excluded.updated_at,
                motivation = excluded.motivation,
                calmness = excluded.calmness,
                emotions = excluded.emotions,
                gratitude = excluded.gratitude
            """;
        command.Parameters.AddWithValue("@date", Iso(date));
        command.Parameters.AddWithValue("@mood", mood);
        command.Parameters.AddWithValue("@energy", energy);
        command.Parameters.AddWithValue("@stress", stress);
        command.Parameters.AddWithValue("@reflection", (object?)text ?? DBNull.Value);
        command.Parameters.AddWithValue("@now", now);
        command.Parameters.AddWithValue("@motivation", (object?)motivation ?? DBNull.Value);
        command.Parameters.AddWithValue("@calmness", (object?)calmness ?? DBNull.Value);
        command.Parameters.AddWithValue("@emotions", string.Join(",", emotionList));
        command.Parameters.AddWithValue("@gratitude", (object?)thanks ?? DBNull.Value);
        command.ExecuteNonQuery();
        return new Checkin(Iso(date), mood, energy, stress, text, now, motivation, calmness, emotionList, thanks);
    }

    public Checkin? GetCheckin(DateOnly date)
    {
        using var connection = Open();
        return ReadCheckins(connection, "WHERE date = @date", command => command.Parameters.AddWithValue("@date", Iso(date))).FirstOrDefault();
    }

    public IReadOnlyList<Checkin> GetCheckinsBetween(DateOnly from, DateOnly to)
    {
        using var connection = Open();
        return ReadCheckins(connection, "WHERE date BETWEEN @from AND @to", command =>
        {
            command.Parameters.AddWithValue("@from", Iso(from));
            command.Parameters.AddWithValue("@to", Iso(to));
        });
    }

    // ---------- Tagebuch ----------

    private static JournalEntry ReadJournalEntry(SqliteDataReader reader) => new(
        reader.GetInt64(0),
        reader.GetString(1),
        reader.GetString(2),
        reader.GetString(3),
        reader.IsDBNull(4) ? null : reader.GetInt32(4),
        reader.IsDBNull(5) ? Array.Empty<string>() : ParseCsv(reader.GetString(5)),
        reader.IsDBNull(6) ? null : reader.GetString(6),
        reader.GetString(7),
        reader.GetString(8));

    private static List<JournalEntry> ReadJournalEntries(SqliteConnection connection, string where, Action<SqliteCommand>? bind)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, date, title, body, mood, tags, prompt, created_at, updated_at FROM journal_entries " + where + " ORDER BY date DESC, id DESC";
        bind?.Invoke(command);
        using var reader = command.ExecuteReader();
        var entries = new List<JournalEntry>();
        while (reader.Read()) entries.Add(ReadJournalEntry(reader));
        return entries;
    }

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);

    public IReadOnlyList<JournalEntry> GetJournalEntries(DateOnly from, DateOnly to, string? query = null)
    {
        var search = (query ?? string.Empty).Trim();
        using var connection = Open();
        if (search.Length == 0)
        {
            return ReadJournalEntries(connection, "WHERE date BETWEEN @from AND @to", command =>
            {
                command.Parameters.AddWithValue("@from", Iso(from));
                command.Parameters.AddWithValue("@to", Iso(to));
            });
        }

        return ReadJournalEntries(connection, "WHERE date BETWEEN @from AND @to AND (title LIKE @q ESCAPE '\\' OR body LIKE @q ESCAPE '\\' OR tags LIKE @q ESCAPE '\\')", command =>
        {
            command.Parameters.AddWithValue("@from", Iso(from));
            command.Parameters.AddWithValue("@to", Iso(to));
            command.Parameters.AddWithValue("@q", "%" + EscapeLike(search) + "%");
        });
    }

    public JournalEntry? GetJournalEntry(long id)
    {
        using var connection = Open();
        return ReadJournalEntries(connection, "WHERE id = @id", command => command.Parameters.AddWithValue("@id", id)).FirstOrDefault();
    }

    public JournalEntry AddJournalEntry(ValidatedJournal entry)
    {
        var now = Now();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO journal_entries(date, title, body, mood, tags, prompt, created_at, updated_at)
            VALUES (@date, @title, @body, @mood, @tags, @prompt, @now, @now)
            RETURNING id
            """;
        command.Parameters.AddWithValue("@date", entry.Date);
        command.Parameters.AddWithValue("@title", entry.Title);
        command.Parameters.AddWithValue("@body", entry.Body);
        command.Parameters.AddWithValue("@mood", (object?)entry.Mood ?? DBNull.Value);
        command.Parameters.AddWithValue("@tags", string.Join(",", entry.Tags));
        command.Parameters.AddWithValue("@prompt", (object?)entry.Prompt ?? DBNull.Value);
        command.Parameters.AddWithValue("@now", now);
        var id = (long)(command.ExecuteScalar() ?? 0L);
        return new JournalEntry(id, entry.Date, entry.Title, entry.Body, entry.Mood, entry.Tags, entry.Prompt, now, now);
    }

    public JournalEntry? UpdateJournalEntry(long id, ValidatedJournal entry)
    {
        var now = Now();
        using var connection = Open();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                UPDATE journal_entries
                SET date = @date, title = @title, body = @body, mood = @mood, tags = @tags, prompt = @prompt, updated_at = @now
                WHERE id = @id
                """;
            command.Parameters.AddWithValue("@id", id);
            command.Parameters.AddWithValue("@date", entry.Date);
            command.Parameters.AddWithValue("@title", entry.Title);
            command.Parameters.AddWithValue("@body", entry.Body);
            command.Parameters.AddWithValue("@mood", (object?)entry.Mood ?? DBNull.Value);
            command.Parameters.AddWithValue("@tags", string.Join(",", entry.Tags));
            command.Parameters.AddWithValue("@prompt", (object?)entry.Prompt ?? DBNull.Value);
            command.Parameters.AddWithValue("@now", now);
            if (command.ExecuteNonQuery() == 0) return null;
        }

        return ReadJournalEntries(connection, "WHERE id = @id", command => command.Parameters.AddWithValue("@id", id)).FirstOrDefault();
    }

    public bool DeleteJournalEntry(long id)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM journal_entries WHERE id = @id";
        command.Parameters.AddWithValue("@id", id);
        return command.ExecuteNonQuery() > 0;
    }

    public JournalStats GetJournalStats(DateOnly today)
    {
        using var connection = Open();
        return JournalStatsBuilder.Build(ReadJournalEntries(connection, "", null), today);
    }

    public JournalReport GetJournal(DateOnly to, int days, string? query = null)
    {
        var from = to.AddDays(-(days - 1));
        var entries = GetJournalEntries(from, to, query);
        return new JournalReport(Iso(from), Iso(to), (query ?? string.Empty).Trim(), entries, GetJournalStats(to));
    }

    // ---------- Lebensrad ----------

    private static LifeAreaSnapshot ReadLifeAreaSnapshot(SqliteDataReader reader)
    {
        var date = reader.GetString(0);
        var json = reader.GetString(1);
        var updatedAt = reader.GetString(2);
        Dictionary<string, int>? parsed = null;
        try { parsed = JsonSerializer.Deserialize<Dictionary<string, int>>(json); }
        catch (JsonException) { parsed = null; }
        var scores = new Dictionary<string, int>();
        foreach (var area in LifeAreaCatalog.Areas)
            if (parsed is not null && parsed.TryGetValue(area, out var score)) scores[area] = score;
        return new LifeAreaSnapshot(date, scores, LifeAreaValidator.Average(scores), updatedAt);
    }

    public LifeAreaSnapshot SaveLifeAreas(DateOnly date, IReadOnlyDictionary<string, int> scores)
    {
        var ordered = new Dictionary<string, int>();
        foreach (var area in LifeAreaCatalog.Areas)
            if (scores.TryGetValue(area, out var score)) ordered[area] = score;
        var now = Now();
        var json = JsonSerializer.Serialize(ordered);
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO life_area_snapshots(date, scores, updated_at)
            VALUES (@date, @scores, @now)
            ON CONFLICT(date) DO UPDATE SET scores = excluded.scores, updated_at = excluded.updated_at
            """;
        command.Parameters.AddWithValue("@date", Iso(date));
        command.Parameters.AddWithValue("@scores", json);
        command.Parameters.AddWithValue("@now", now);
        command.ExecuteNonQuery();
        return new LifeAreaSnapshot(Iso(date), ordered, LifeAreaValidator.Average(ordered), now);
    }

    private static List<LifeAreaSnapshot> ReadLifeAreaSnapshots(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT date, scores, updated_at FROM life_area_snapshots ORDER BY date DESC";
        using var reader = command.ExecuteReader();
        var list = new List<LifeAreaSnapshot>();
        while (reader.Read()) list.Add(ReadLifeAreaSnapshot(reader));
        return list;
    }

    public IReadOnlyList<LifeAreaSnapshot> GetLifeAreaSnapshots(int limit = 6)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT date, scores, updated_at FROM life_area_snapshots ORDER BY date DESC LIMIT @limit";
        command.Parameters.AddWithValue("@limit", Math.Clamp(limit, 1, 100));
        using var reader = command.ExecuteReader();
        var list = new List<LifeAreaSnapshot>();
        while (reader.Read()) list.Add(ReadLifeAreaSnapshot(reader));
        return list;
    }

    public LifeAreaSnapshot? GetLatestLifeAreas() => GetLifeAreaSnapshots(1).FirstOrDefault();

    // ---------- Zusammengesetzte Sichten ----------

    public DayView GetDay(DateOnly date)
    {
        var sleepLogs = GetSleepLogs(date);
        return new DayView(Iso(date), GetTasks(date), GetHabitDays(date), PlannerStats.PrimarySleep(sleepLogs), GetEffectiveHealth(date), GetCheckin(date));
    }

    public MentalReport GetMental(DateOnly to, int days)
    {
        var from = to.AddDays(-(days - 1));
        var checkins = GetCheckinsBetween(from, to);
        var sleepByDate = GetSleepLogsBetween(from, to).GroupBy(log => log.Date).ToDictionary(group => group.Key, group => group.ToList());
        var entries = checkins.Select(checkin => new MentalEntry(
            checkin.Date,
            checkin.Mood,
            checkin.Energy,
            checkin.Stress,
            checkin.Reflection,
            sleepByDate.TryGetValue(checkin.Date, out var logs) ? PlannerStats.PrimarySleep(logs)?.DurationMinutes : null,
            checkin.Motivation,
            checkin.Calmness,
            checkin.Emotions,
            checkin.Gratitude)).ToList();
        var emotionStats = checkins
            .SelectMany(checkin => checkin.Emotions ?? Array.Empty<string>())
            .GroupBy(emotion => emotion, StringComparer.Ordinal)
            .Select(group => new EmotionStat(group.Key, group.Count()))
            .OrderByDescending(stat => stat.Count)
            .ThenBy(stat => stat.Emotion, StringComparer.Ordinal)
            .ToList();
        return new MentalReport(Iso(from), Iso(to), entries, PlannerStats.BuildTrend(entries), emotionStats, GetJournalStats(to));
    }

    public WeekView GetWeek(DateOnly anyDateInWeek, DateOnly today)
    {
        var start = PlannerStats.StartOfWeek(anyDateInWeek);
        var end = start.AddDays(6);
        return PlannerStats.BuildWeek(
            start,
            today,
            GetTasksBetween(start, end),
            GetHabits(),
            GetAllHabitLogDates(),
            GetSleepLogsBetween(start, end),
            GetHealthLogsBetween(start, end),
            GetCheckinsBetween(start, end));
    }

    public PlannerExport Export()
    {
        using var connection = Open();
        return new PlannerExport(
            "daily-planner",
            "1.1",
            Now(),
            ReadTasks(connection, "", null),
            GetHabits(),
            ReadHabitLogs(connection),
            ReadSleepLogs(connection, "", null),
            ReadHealthLogs(connection, "", null),
            ReadCheckins(connection, "", null),
            ReadJournalEntries(connection, "", null),
            ReadLifeAreaSnapshots(connection));
    }

    private static List<HabitLogEntry> ReadHabitLogs(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT habit_id, date FROM habit_logs ORDER BY date, habit_id";
        using var reader = command.ExecuteReader();
        var entries = new List<HabitLogEntry>();
        while (reader.Read()) entries.Add(new HabitLogEntry(reader.GetInt64(0), reader.GetString(1)));
        return entries;
    }

    // ---------- Demo-Daten (frei erfunden) ----------

    public bool IsEmpty()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT (SELECT COUNT(*) FROM tasks) + (SELECT COUNT(*) FROM habits) + (SELECT COUNT(*) FROM sleep_logs) + (SELECT COUNT(*) FROM health_logs) + (SELECT COUNT(*) FROM checkins) + (SELECT COUNT(*) FROM journal_entries) + (SELECT COUNT(*) FROM life_area_snapshots)";
        return (long)(command.ExecuteScalar() ?? 0L) == 0;
    }

    public bool SeedDemo(DateOnly today)
    {
        if (!IsEmpty()) return false;

        var habits = new[] { AddHabit("Wasser trinken"), AddHabit("10 Minuten bewegen"), AddHabit("Handy aus dem Schlafzimmer") };

        var doneTask = AddTask(today.AddDays(-1), "Demo: Wochenplanung ansehen");
        SetTaskDone(doneTask.Id, true);
        var todayDone = AddTask(today, "Demo: 20 Minuten spazieren");
        SetTaskDone(todayDone.Id, true);
        AddTask(today, "Demo: Wasserflasche auffüllen");
        AddTask(today.AddDays(1), "Demo: Wocheneinkauf planen");

        int[] durations = { 432, 455, 410, 470, 445, 482, 460 };
        int[] steps = { 6420, 8130, 5240, 9310, 7680, 10120, 8340 };
        int[] active = { 28, 45, 22, 62, 38, 75, 41 };
        int[] rhr = { 59, 58, 60, 57, 58, 56, 58 };
        double[] weights = { 74.8, 74.6, 74.6, 74.4, 74.5, 74.3, 74.3 };
        for (var i = 0; i < 7; i++)
        {
            var date = today.AddDays(i - 6);
            var duration = durations[i];
            var deep = (int)Math.Round(duration * 0.21);
            var rem = (int)Math.Round(duration * 0.22);
            var core = duration - deep - rem;
            UpsertSleep(new ValidatedSleep(Iso(date), duration, 15 + (i % 4) * 5, core, rem, deep, "apple-watch"));
            UpsertHealth(new ValidatedHealth(Iso(date), steps[i], null, active[i], rhr[i], i % 2 == 0 ? weights[i] : null, "apple-watch"));
        }

        MergeManualHealth(today, null, 750, null, null, null);
        MergeManualHealth(today.AddDays(-1), null, 1500, null, null, null);
        MergeManualHealth(today.AddDays(-2), null, 1250, null, null, null);

        for (var daysAgo = 0; daysAgo < 7; daysAgo++)
        {
            var date = today.AddDays(-daysAgo);
            SetHabitLog(habits[0].Id, date, true);
            if (daysAgo is >= 1 and <= 4) SetHabitLog(habits[1].Id, date, true);
            if (daysAgo % 3 == 0) SetHabitLog(habits[2].Id, date, true);
        }

        SaveCheckin(today.AddDays(-4), 3, 2, 4, "Demo-Notiz: kurze Nacht, wenig Energie.", 2, 2, new[] { "müde", "unruhig" }, null);
        SaveCheckin(today.AddDays(-3), 3, 3, 3, "Demo-Notiz: ruhiger Arbeitstag.", 3, 3, new[] { "gelassen" }, "Demo-Dankbarkeit: ruhiger Abend mit Tee.");
        SaveCheckin(today.AddDays(-2), 4, 3, 2, "Demo-Notiz: Spaziergang in der Mittagspause.", 3, 4, new[] { "zufrieden", "ruhig" }, "Demo-Dankbarkeit: Sonne in der Mittagspause.");
        SaveCheckin(today.AddDays(-1), 4, 4, 2, "Demo-Notiz: gut geschlafen, Fokus am Vormittag.", 4, 4, new[] { "energiegeladen", "stolz" }, "Demo-Dankbarkeit: produktiver Vormittag.");
        SaveCheckin(today, 4, 3, 2, null, 4, 3, new[] { "zufrieden", "ruhig" }, "Demo-Dankbarkeit: warme Dusche und ein ruhiger Abend.");

        AddJournalEntry(new ValidatedJournal(Iso(today.AddDays(-4)), "Demo-Eintrag: Müder Start", "Demo-Text: Die Nacht war kurz. Heute fällt mir der Start schwer, deshalb mache ich es mir leicht: ein Glas Wasser, zehn Minuten Pause und nur die wichtigste Aufgabe.", 3, new[] { "demo", "energie" }, "Was hilft mir an müden Tagen?"));
        AddJournalEntry(new ValidatedJournal(Iso(today.AddDays(-2)), "Demo-Eintrag: Spaziergang", "Demo-Text: In der Mittagspause bin ich zwanzig Minuten um den Block gegangen. Danach war mein Kopf deutlich klarer und ich konnte den Nachmittag ruhiger angehen.", 4, new[] { "demo", "dankbarkeit" }, null));
        AddJournalEntry(new ValidatedJournal(Iso(today.AddDays(-1)), "Demo-Eintrag: Fokus am Vormittag", "Demo-Text: Nach dem Frühstück habe ich das Handy weggelegt und zwei Stunden am Stück gearbeitet. Das hat sich gut angefühlt. Abends war ich zufrieden, aber auch ein bisschen müde.", 4, new[] { "demo", "arbeit" }, null));
        AddJournalEntry(new ValidatedJournal(Iso(today), "Demo-Eintrag: Morgenroutine", "Demo-Text: Heute früh habe ich mir bewusst Zeit für einen ruhigen Start genommen. Ich möchte diese Woche jeden Morgen fünf Minuten schreiben, bevor ich den Tag plane.", 4, new[] { "demo", "morgen" }, "Was hat dir heute Energie gegeben?"));

        SaveLifeAreas(today, new Dictionary<string, int>
        {
            ["arbeit"] = 6,
            ["beziehungen"] = 7,
            ["gesundheit"] = 7,
            ["wachstum"] = 8,
            ["freizeit"] = 5,
            ["sinn"] = 7,
        });
        return true;
    }
}
