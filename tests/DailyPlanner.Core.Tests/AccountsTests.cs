using Microsoft.Data.Sqlite;

namespace DailyPlanner.Core.Tests;

public sealed class AccountsTests : IDisposable
{
    private readonly string _directory;
    private readonly AuthStore _auth;
    private DateTimeOffset _now = new(2026, 12, 30, 8, 0, 0, TimeSpan.Zero);

    public AccountsTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "dp-accounts-" + Guid.NewGuid().ToString("N"));
        _auth = new AuthStore(Path.Combine(_directory, "accounts.db"), () => _now);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
    }

    private static DateOnly D(string value) => DateOnly.ParseExact(value, "yyyy-MM-dd");

    [Fact]
    public void Register_ValidiertEingabenUndLegtProfilAn()
    {
        Assert.NotNull(_auth.Register("ab", "geheim12").Error);
        Assert.NotNull(_auth.Register("bad name", "geheim12").Error);
        Assert.NotNull(_auth.Register("üser", "geheim12").Error);
        Assert.NotNull(_auth.Register(new string('a', 33), "geheim12").Error);
        Assert.NotNull(_auth.Register("jonas", "kurz").Error);
        Assert.NotNull(_auth.Register("jonas", new string('x', AuthStore.MaxPasswordLength + 1)).Error);
        Assert.Equal(0, _auth.UserCount());

        var result = _auth.Register("  jonas.j_1-x  ", "geheim12");

        Assert.True(result.Success);
        Assert.Equal("jonas.j_1-x", result.Value!.Username);
        Assert.Equal(1, result.Value.Id);
        var profile = _auth.GetProfile(result.Value.Id)!;
        Assert.Equal("jonas.j_1-x", profile.DisplayName);
        Assert.Equal(string.Empty, profile.Goal);
        Assert.Equal(AuthStore.FocusAreaKeys, profile.FocusAreas);
        Assert.Equal("teal", profile.Accent);
        Assert.Equal("auto", profile.Theme);
        Assert.False(profile.OnboardingDone);
    }

    [Fact]
    public void Register_LehntDoppelteBenutzernamenAb()
    {
        Assert.True(_auth.Register("Jonas", "geheim12").Success);

        var duplicate = _auth.Register("jonas", "anderes12");

        Assert.False(duplicate.Success);
        Assert.Equal(409, duplicate.StatusCode);
        Assert.Contains("bereits vergeben", duplicate.Error);
        Assert.Equal(1, _auth.UserCount());
    }

    [Fact]
    public void Passwort_WirdNurAlsHashMitSalzGespeichert()
    {
        _auth.Register("jonas", "geheim12");
        _auth.Register("maria", "geheim12");

        using var connection = new SqliteConnection($"Data Source={Path.Combine(_directory, "accounts.db")}");
        connection.Open();
        var hashes = new List<string>();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT username, password_hash, password_salt, password_iterations FROM users ORDER BY id";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var hash = reader.GetString(1);
            var salt = reader.GetString(2);
            Assert.DoesNotContain("geheim12", hash);
            Assert.DoesNotContain("geheim12", salt);
            Assert.True(hash.Length >= 32);
            Assert.True(salt.Length >= 16);
            Assert.Equal(AuthStore.PasswordIterations, reader.GetInt32(3));
            hashes.Add(hash);
        }

        Assert.Equal(2, hashes.Count);
        Assert.NotEqual(hashes[0], hashes[1]);
    }

    [Fact]
    public void Login_PrueftPasswortUndLegtSitzungAn()
    {
        _auth.Register("jonas", "geheim12");

        Assert.Null(_auth.Authenticate("jonas", "falsch12"));
        Assert.Null(_auth.Authenticate("gibtsnicht", "geheim12"));
        Assert.Null(_auth.Authenticate("jonas", null));

        var session = _auth.Authenticate("JONAS", "geheim12");
        Assert.NotNull(session);
        Assert.Equal("jonas", session!.User.Username);
        Assert.False(string.IsNullOrWhiteSpace(session.Token));
        Assert.True(session.ExpiresAt > _now);

        var resolved = _auth.ResolveSession(session.Token);
        Assert.NotNull(resolved);
        Assert.Equal(session.User.Id, resolved!.User.Id);
        Assert.Equal(session.Token, resolved.Token);
        Assert.Equal("jonas", resolved.Profile.DisplayName);
        Assert.Null(_auth.ResolveSession("ungueltig"));
        Assert.Null(_auth.ResolveSession(null));
    }

    [Fact]
    public void Sitzung_LaeuftAbUndLaesstSichAbmelden()
    {
        _auth.Register("jonas", "geheim12");
        var session = _auth.Authenticate("jonas", "geheim12")!;
        Assert.NotNull(_auth.ResolveSession(session.Token));

        _now = _now.AddDays(AuthStore.SessionDays + 1);
        Assert.Null(_auth.ResolveSession(session.Token));

        var fresh = _auth.Authenticate("jonas", "geheim12")!;
        Assert.NotEqual(session.Token, fresh.Token);
        Assert.NotNull(_auth.ResolveSession(fresh.Token));
        Assert.True(_auth.EndSession(fresh.Token));
        Assert.Null(_auth.ResolveSession(fresh.Token));
        Assert.False(_auth.EndSession(fresh.Token));
    }

    [Fact]
    public void ProfilUpdate_ValidiertSpeichertUndBleibtFuerAndereKontenGetrennt()
    {
        var jonas = _auth.Register("jonas", "geheim12").Value!;
        var maria = _auth.Register("maria", "geheim12").Value!;

        var updated = _auth.UpdateProfile(jonas.Id, new ProfileUpdate(
            "  Jonas J.  ", " Besser schlafen ", new[] { "ai", "sleep", "ai" }, "violet", "dark", true));

        Assert.True(updated.Success);
        Assert.Equal("Jonas J.", updated.Value!.DisplayName);
        Assert.Equal("Besser schlafen", updated.Value.Goal);
        Assert.Equal(new[] { "sleep", "ai" }, updated.Value.FocusAreas);
        Assert.Equal("violet", updated.Value.Accent);
        Assert.Equal("dark", updated.Value.Theme);
        Assert.True(updated.Value.OnboardingDone);

        var stored = _auth.GetProfile(jonas.Id)!;
        Assert.Equal("Jonas J.", stored.DisplayName);
        Assert.True(stored.OnboardingDone);
        Assert.Equal(new[] { "sleep", "ai" }, stored.FocusAreas);
        var other = _auth.GetProfile(maria.Id)!;
        Assert.Equal("maria", other.DisplayName);
        Assert.False(other.OnboardingDone);
        Assert.Equal(AuthStore.FocusAreaKeys, other.FocusAreas);

        Assert.False(_auth.UpdateProfile(jonas.Id, new ProfileUpdate("", "x", null, null, null, false)).Success);
        Assert.False(_auth.UpdateProfile(jonas.Id, new ProfileUpdate(new string('a', 41), "x", null, null, null, false)).Success);
        Assert.False(_auth.UpdateProfile(jonas.Id, new ProfileUpdate("Jonas", new string('g', 201), null, null, null, false)).Success);
        Assert.False(_auth.UpdateProfile(jonas.Id, new ProfileUpdate("Jonas", "x", Array.Empty<string>(), null, null, false)).Success);
        Assert.False(_auth.UpdateProfile(jonas.Id, new ProfileUpdate("Jonas", "x", new[] { "tasks", "gaming" }, null, null, false)).Success);
        Assert.False(_auth.UpdateProfile(jonas.Id, new ProfileUpdate("Jonas", "x", null, "neon", null, false)).Success);
        Assert.False(_auth.UpdateProfile(jonas.Id, new ProfileUpdate("Jonas", "x", null, null, "neon", false)).Success);
        Assert.Equal(404, _auth.UpdateProfile(999, new ProfileUpdate("X", "", null, null, null, true)).StatusCode);
        Assert.Equal("Jonas J.", _auth.GetProfile(jonas.Id)!.DisplayName);

        var keepAreas = _auth.UpdateProfile(jonas.Id, new ProfileUpdate("Jonas", null, null, null, null, false));
        Assert.True(keepAreas.Success);
        Assert.Equal(new[] { "sleep", "ai" }, keepAreas.Value!.FocusAreas);
        Assert.True(keepAreas.Value.OnboardingDone);
        Assert.Equal(string.Empty, keepAreas.Value.Goal);
    }

    [Fact]
    public void BenutzersucheUndPrimaeresKonto()
    {
        Assert.Null(_auth.GetPrimaryUser());
        var first = _auth.Register("Jonas", "geheim12").Value!;
        var second = _auth.Register("maria", "geheim12").Value!;

        Assert.Equal(2, _auth.UserCount());
        Assert.Equal(first.Id, _auth.GetPrimaryUser()!.Id);
        Assert.Equal(second.Id, _auth.FindUser("MARIA")!.Id);
        Assert.Null(_auth.FindUser("niemand"));
        Assert.Null(_auth.FindUser("  "));
    }

    [Fact]
    public void StoreProvider_IsoliertKontenUndUebernimmtAlteEinzelplatzDaten()
    {
        var legacyPath = Path.Combine(_directory, "daily-planner.db");
        var legacy = new PlannerStore(legacyPath);
        legacy.AddTask(D("2026-12-29"), "Alte Aufgabe");
        SqliteConnection.ClearAllPools();

        var provider = new UserStoreProvider(_directory, legacyPath);
        Assert.True(provider.ClaimLegacy(1));
        Assert.False(provider.ClaimLegacy(1));
        Assert.False(File.Exists(legacyPath));
        Assert.Equal(Path.Combine(_directory, "users", "user-1.db"), provider.UserDbPath(1));

        var first = provider.GetStore(1);
        var second = provider.GetStore(2);
        Assert.Contains(first.GetTasks(D("2026-12-29")), task => task.Title == "Alte Aufgabe");
        Assert.Empty(second.GetTasks(D("2026-12-29")));
        second.AddTask(D("2026-12-29"), "Nur Maria");
        Assert.DoesNotContain(first.GetTasks(D("2026-12-29")), task => task.Title == "Nur Maria");
        Assert.True(File.Exists(provider.UserDbPath(1)));
        Assert.True(File.Exists(provider.UserDbPath(2)));
    }

    [Fact]
    public void StoreProvider_SeedDemoNurFuerLeereNeueKonten()
    {
        var provider = new UserStoreProvider(_directory);
        var demo = provider.GetStore(1, seedDemo: true, today: D("2026-12-30"));
        Assert.Equal(3, demo.GetHabits().Count);
        Assert.Equal(2, demo.GetTasks(D("2026-12-30")).Count);

        var plain = provider.GetStore(2, seedDemo: false, today: D("2026-12-30"));
        Assert.Empty(plain.GetTasks(D("2026-12-30")));
        Assert.Empty(plain.GetHabits());

        var reloaded = new UserStoreProvider(_directory).GetStore(1, seedDemo: true, today: D("2026-12-30"));
        Assert.Equal(2, reloaded.GetTasks(D("2026-12-30")).Count);
    }
}
