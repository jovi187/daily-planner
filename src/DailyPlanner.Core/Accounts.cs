using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace DailyPlanner.Core;

public sealed record AuthUser(long Id, string Username, string CreatedAt);

public sealed record UserProfile(
    long UserId,
    string DisplayName,
    string Goal,
    IReadOnlyList<string> FocusAreas,
    string Accent,
    string Theme,
    bool OnboardingDone,
    string UpdatedAt);

public sealed record AuthSession(string Token, DateTimeOffset ExpiresAt, AuthUser User, UserProfile Profile);

public sealed record ProfileUpdate(
    string? DisplayName,
    string? Goal,
    IReadOnlyList<string>? FocusAreas,
    string? Accent,
    string? Theme,
    bool CompleteOnboarding);

public sealed record AuthResult<T>(T? Value, string? Error, int StatusCode = 400) where T : class
{
    public bool Success => Value is not null && Error is null;
    public static AuthResult<T> Ok(T value) => new(value, null, 200);
    public static AuthResult<T> Fail(string error, int statusCode = 400) => new(null, error, statusCode);
}

/// <summary>Lokale Konten, Sitzungen und Profile in einer eigenen SQLite-Datei (accounts.db).</summary>
public sealed partial class AuthStore
{
    public const int SessionDays = 30;
    public const int PasswordIterations = 210_000;
    public const int MinPasswordLength = 8;
    public const int MaxPasswordLength = 200;
    public const string SessionCookieName = "dp_session";

    public static readonly IReadOnlyList<string> FocusAreaKeys = ["tasks", "habits", "sleep", "health", "checkin", "ai"];
    public static readonly IReadOnlyList<string> AccentKeys = ["teal", "violet", "coral", "ocean", "amber"];
    public static readonly IReadOnlyList<string> ThemeKeys = ["auto", "light", "dark"];

    private readonly string _connectionString;
    private readonly Func<DateTimeOffset> _clock;

    public AuthStore(string dbPath, Func<DateTimeOffset>? clock = null)
    {
        var fullPath = Path.GetFullPath(dbPath);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = fullPath, ForeignKeys = true }.ToString();
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        Initialize();
    }

    private string Iso(DateTimeOffset value) => value.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);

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
            CREATE TABLE IF NOT EXISTS users (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                username TEXT NOT NULL UNIQUE COLLATE NOCASE,
                password_salt TEXT NOT NULL,
                password_hash TEXT NOT NULL,
                password_iterations INTEGER NOT NULL,
                created_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS sessions (
                token_hash TEXT PRIMARY KEY,
                user_id INTEGER NOT NULL REFERENCES users(id) ON DELETE CASCADE,
                created_at TEXT NOT NULL,
                expires_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_sessions_user ON sessions(user_id);

            CREATE TABLE IF NOT EXISTS profiles (
                user_id INTEGER PRIMARY KEY REFERENCES users(id) ON DELETE CASCADE,
                display_name TEXT NOT NULL,
                goal TEXT NOT NULL DEFAULT '',
                focus_areas TEXT NOT NULL,
                accent TEXT NOT NULL DEFAULT 'teal',
                theme TEXT NOT NULL DEFAULT 'auto',
                onboarding_done INTEGER NOT NULL DEFAULT 0,
                updated_at TEXT NOT NULL
            );
            """;
        command.ExecuteNonQuery();
    }

    public int UserCount()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM users";
        return Convert.ToInt32(command.ExecuteScalar() ?? 0L, CultureInfo.InvariantCulture);
    }

    public AuthUser? GetPrimaryUser()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, username, created_at FROM users ORDER BY id LIMIT 1";
        using var reader = command.ExecuteReader();
        return reader.Read() ? new AuthUser(reader.GetInt64(0), reader.GetString(1), reader.GetString(2)) : null;
    }

    public AuthUser? FindUser(string? usernameInput)
    {
        var username = (usernameInput ?? string.Empty).Trim();
        if (username.Length == 0) return null;
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, username, created_at FROM users WHERE username = @username";
        command.Parameters.AddWithValue("@username", username);
        using var reader = command.ExecuteReader();
        return reader.Read() ? new AuthUser(reader.GetInt64(0), reader.GetString(1), reader.GetString(2)) : null;
    }

    public AuthResult<AuthUser> Register(string? usernameInput, string? password)
    {
        var username = (usernameInput ?? string.Empty).Trim();
        if (username.Length is < 3 or > 32 || !UsernamePattern().IsMatch(username))
            return AuthResult<AuthUser>.Fail("Benutzername muss 3 bis 32 Zeichen lang sein und darf nur Buchstaben, Ziffern, Punkt, Bindestrich und Unterstrich enthalten.");
        if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength)
            return AuthResult<AuthUser>.Fail($"Passwort muss mindestens {MinPasswordLength} Zeichen lang sein.");
        if (password.Length > MaxPasswordLength)
            return AuthResult<AuthUser>.Fail($"Passwort darf höchstens {MaxPasswordLength} Zeichen lang sein.");

        using var connection = Open();
        using (var check = connection.CreateCommand())
        {
            check.CommandText = "SELECT 1 FROM users WHERE username = @username";
            check.Parameters.AddWithValue("@username", username);
            if (check.ExecuteScalar() is not null)
                return AuthResult<AuthUser>.Fail("Dieser Benutzername ist bereits vergeben.", 409);
        }

        var now = _clock();
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, PasswordIterations, HashAlgorithmName.SHA256, 32);
        long id;
        try
        {
            using var insert = connection.CreateCommand();
            insert.CommandText = """
                INSERT INTO users(username, password_salt, password_hash, password_iterations, created_at)
                VALUES (@username, @salt, @hash, @iterations, @now)
                RETURNING id
                """;
            insert.Parameters.AddWithValue("@username", username);
            insert.Parameters.AddWithValue("@salt", Convert.ToBase64String(salt));
            insert.Parameters.AddWithValue("@hash", Convert.ToBase64String(hash));
            insert.Parameters.AddWithValue("@iterations", PasswordIterations);
            insert.Parameters.AddWithValue("@now", Iso(now));
            id = (long)(insert.ExecuteScalar() ?? 0L);
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
        {
            return AuthResult<AuthUser>.Fail("Dieser Benutzername ist bereits vergeben.", 409);
        }

        using (var profile = connection.CreateCommand())
        {
            profile.CommandText = """
                INSERT INTO profiles(user_id, display_name, goal, focus_areas, accent, theme, onboarding_done, updated_at)
                VALUES (@id, @name, '', @focus, 'teal', 'auto', 0, @now)
                """;
            profile.Parameters.AddWithValue("@id", id);
            profile.Parameters.AddWithValue("@name", username);
            profile.Parameters.AddWithValue("@focus", string.Join(",", FocusAreaKeys));
            profile.Parameters.AddWithValue("@now", Iso(now));
            profile.ExecuteNonQuery();
        }

        return AuthResult<AuthUser>.Ok(new AuthUser(id, username, Iso(now)));
    }

    public AuthSession? Authenticate(string? usernameInput, string? password)
    {
        var username = (usernameInput ?? string.Empty).Trim();
        if (username.Length is 0 or > 32 || string.IsNullOrEmpty(password) || password.Length > MaxPasswordLength) return null;

        using var connection = Open();
        long id;
        byte[] salt, expected;
        int iterations;
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT id, password_salt, password_hash, password_iterations FROM users WHERE username = @username";
            command.Parameters.AddWithValue("@username", username);
            using var reader = command.ExecuteReader();
            if (!reader.Read())
            {
                reader.Close();
                // Gleiche Rechenzeit auch ohne Konto, damit die Antwortzeit keinen Benutzernamen verrät.
                _ = Rfc2898DeriveBytes.Pbkdf2(password, new byte[16], PasswordIterations, HashAlgorithmName.SHA256, 32);
                return null;
            }

            id = reader.GetInt64(0);
            salt = Convert.FromBase64String(reader.GetString(1));
            expected = Convert.FromBase64String(reader.GetString(2));
            iterations = reader.GetInt32(3);
        }

        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected) ? StartSession(id) : null;
    }

    /// <summary>Legt eine neue Sitzung an und liefert den Klartext-Token (in der DB steht nur sein SHA-256-Hash).</summary>
    public AuthSession? StartSession(long userId)
    {
        using var connection = Open();
        var user = ReadUser(connection, userId);
        if (user is null) return null;
        var profile = ReadProfile(connection, userId) ?? InsertDefaultProfile(connection, user);
        var now = _clock();
        var nowIso = Iso(now);
        var expires = now.AddDays(SessionDays);
        var token = NewToken();
        var tokenHash = HashToken(token);

        using (var prune = connection.CreateCommand())
        {
            prune.CommandText = "DELETE FROM sessions WHERE expires_at <= @now";
            prune.Parameters.AddWithValue("@now", nowIso);
            prune.ExecuteNonQuery();
        }

        using (var insert = connection.CreateCommand())
        {
            insert.CommandText = "INSERT INTO sessions(token_hash, user_id, created_at, expires_at) VALUES (@hash, @userId, @now, @expires)";
            insert.Parameters.AddWithValue("@hash", tokenHash);
            insert.Parameters.AddWithValue("@userId", userId);
            insert.Parameters.AddWithValue("@now", nowIso);
            insert.Parameters.AddWithValue("@expires", Iso(expires));
            insert.ExecuteNonQuery();
        }

        return new AuthSession(token, expires, user, profile);
    }

    public AuthSession? ResolveSession(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        var tokenHash = HashToken(token);
        var nowIso = Iso(_clock());
        using var connection = Open();
        AuthUser user;
        string expiresIso;
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT u.id, u.username, u.created_at, s.expires_at
                FROM sessions s
                JOIN users u ON u.id = s.user_id
                WHERE s.token_hash = @hash
                """;
            command.Parameters.AddWithValue("@hash", tokenHash);
            using var reader = command.ExecuteReader();
            if (!reader.Read()) return null;
            user = new AuthUser(reader.GetInt64(0), reader.GetString(1), reader.GetString(2));
            expiresIso = reader.GetString(3);
        }

        if (string.CompareOrdinal(expiresIso, nowIso) <= 0)
        {
            using var delete = connection.CreateCommand();
            delete.CommandText = "DELETE FROM sessions WHERE token_hash = @hash";
            delete.Parameters.AddWithValue("@hash", tokenHash);
            delete.ExecuteNonQuery();
            return null;
        }

        var profile = ReadProfile(connection, user.Id) ?? InsertDefaultProfile(connection, user);
        var expires = DateTimeOffset.Parse(expiresIso, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        return new AuthSession(token, expires, user, profile);
    }

    public bool EndSession(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return false;
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM sessions WHERE token_hash = @hash";
        command.Parameters.AddWithValue("@hash", HashToken(token));
        return command.ExecuteNonQuery() > 0;
    }

    public UserProfile? GetProfile(long userId)
    {
        using var connection = Open();
        return ReadProfile(connection, userId);
    }

    public AuthResult<UserProfile> UpdateProfile(long userId, ProfileUpdate update)
    {
        using var connection = Open();
        var profile = ReadProfile(connection, userId);
        if (profile is null) return AuthResult<UserProfile>.Fail("Konto nicht gefunden.", 404);

        var displayName = (update.DisplayName ?? string.Empty).Trim();
        if (displayName.Length is 0 or > 40)
            return AuthResult<UserProfile>.Fail("Anzeigename muss 1 bis 40 Zeichen lang sein.");
        var goal = (update.Goal ?? string.Empty).Trim();
        if (goal.Length > 200)
            return AuthResult<UserProfile>.Fail("Ziel darf höchstens 200 Zeichen lang sein.");

        IReadOnlyList<string> areas = profile.FocusAreas;
        if (update.FocusAreas is not null)
        {
            var requested = new HashSet<string>();
            foreach (var raw in update.FocusAreas)
            {
                var key = raw.Trim().ToLowerInvariant();
                if (!FocusAreaKeys.Contains(key))
                    return AuthResult<UserProfile>.Fail("Unbekannter Bereich in focusAreas.");
                requested.Add(key);
            }

            if (requested.Count == 0)
                return AuthResult<UserProfile>.Fail("Bitte mindestens einen Bereich wählen.");
            areas = FocusAreaKeys.Where(requested.Contains).ToList();
        }

        var accent = string.IsNullOrWhiteSpace(update.Accent) ? profile.Accent : update.Accent.Trim().ToLowerInvariant();
        if (!AccentKeys.Contains(accent))
            return AuthResult<UserProfile>.Fail("Unbekanntes Farbschema.");
        var theme = string.IsNullOrWhiteSpace(update.Theme) ? profile.Theme : update.Theme.Trim().ToLowerInvariant();
        if (!ThemeKeys.Contains(theme))
            return AuthResult<UserProfile>.Fail("Unbekanntes Design (auto, light oder dark).");

        var onboarding = profile.OnboardingDone || update.CompleteOnboarding;
        var updatedAt = Iso(_clock());
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                UPDATE profiles
                SET display_name = @name, goal = @goal, focus_areas = @focus, accent = @accent, theme = @theme, onboarding_done = @done, updated_at = @now
                WHERE user_id = @id
                """;
            command.Parameters.AddWithValue("@name", displayName);
            command.Parameters.AddWithValue("@goal", goal);
            command.Parameters.AddWithValue("@focus", string.Join(",", areas));
            command.Parameters.AddWithValue("@accent", accent);
            command.Parameters.AddWithValue("@theme", theme);
            command.Parameters.AddWithValue("@done", onboarding ? 1 : 0);
            command.Parameters.AddWithValue("@now", updatedAt);
            command.Parameters.AddWithValue("@id", userId);
            command.ExecuteNonQuery();
        }

        return AuthResult<UserProfile>.Ok(new UserProfile(userId, displayName, goal, areas, accent, theme, onboarding, updatedAt));
    }

    private static AuthUser? ReadUser(SqliteConnection connection, long userId)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, username, created_at FROM users WHERE id = @id";
        command.Parameters.AddWithValue("@id", userId);
        using var reader = command.ExecuteReader();
        return reader.Read() ? new AuthUser(reader.GetInt64(0), reader.GetString(1), reader.GetString(2)) : null;
    }

    private static UserProfile? ReadProfile(SqliteConnection connection, long userId)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT display_name, goal, focus_areas, accent, theme, onboarding_done, updated_at FROM profiles WHERE user_id = @id";
        command.Parameters.AddWithValue("@id", userId);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        var areas = reader.GetString(2).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new UserProfile(
            userId,
            reader.GetString(0),
            reader.GetString(1),
            areas,
            reader.GetString(3),
            reader.GetString(4),
            reader.GetInt64(5) != 0,
            reader.GetString(6));
    }

    private UserProfile InsertDefaultProfile(SqliteConnection connection, AuthUser user)
    {
        var now = Iso(_clock());
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                INSERT OR IGNORE INTO profiles(user_id, display_name, goal, focus_areas, accent, theme, onboarding_done, updated_at)
                VALUES (@id, @name, '', @focus, 'teal', 'auto', 0, @now)
                """;
            command.Parameters.AddWithValue("@id", user.Id);
            command.Parameters.AddWithValue("@name", user.Username);
            command.Parameters.AddWithValue("@focus", string.Join(",", FocusAreaKeys));
            command.Parameters.AddWithValue("@now", now);
            command.ExecuteNonQuery();
        }

        return ReadProfile(connection, user.Id)!;
    }

    private static string NewToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{2,31}$")]
    private static partial Regex UsernamePattern();
}

/// <summary>Jedes Konto bekommt eine eigene SQLite-Datei; eine alte Einzelplatz-DB wird dem ersten Konto zugeordnet.</summary>
public sealed class UserStoreProvider
{
    private readonly string _storageDir;
    private readonly string _legacyDbPath;
    private readonly object _gate = new();
    private readonly Dictionary<long, PlannerStore> _stores = new();

    public UserStoreProvider(string storageDir, string? legacyDbPath = null)
    {
        _storageDir = Path.GetFullPath(storageDir);
        _legacyDbPath = legacyDbPath is null
            ? Path.Combine(_storageDir, "daily-planner.db")
            : Path.GetFullPath(legacyDbPath);
    }

    public string LegacyDbPath => _legacyDbPath;

    public string UserDbPath(long userId) => Path.Combine(_storageDir, "users", $"user-{userId}.db");

    public PlannerStore GetStore(long userId, bool seedDemo = false, DateOnly? today = null)
    {
        lock (_gate)
        {
            if (_stores.TryGetValue(userId, out var existing)) return existing;
            var store = new PlannerStore(UserDbPath(userId));
            if (seedDemo && store.IsEmpty())
                store.SeedDemo(today ?? DateOnly.FromDateTime(DateTime.Now));
            _stores[userId] = store;
            return store;
        }
    }

    /// <summary>Zieht eine vorhandene daily-planner.db der alten Einzelplatz-Version zum ersten Konto um.</summary>
    public bool ClaimLegacy(long userId)
    {
        lock (_gate)
        {
            var target = UserDbPath(userId);
            if (File.Exists(target) || !File.Exists(_legacyDbPath)) return false;
            var directory = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            _stores.Remove(userId);
            MoveIfExists(_legacyDbPath, target);
            MoveIfExists(_legacyDbPath + "-wal", target + "-wal");
            MoveIfExists(_legacyDbPath + "-shm", target + "-shm");
            return true;
        }
    }

    private static void MoveIfExists(string source, string target)
    {
        if (File.Exists(source)) File.Move(source, target);
    }
}
