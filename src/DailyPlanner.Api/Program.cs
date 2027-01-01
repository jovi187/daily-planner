using System.Text.Json;
using System.Xml;
using DailyPlanner.Api;
using DailyPlanner.Core;
using Microsoft.AspNetCore.StaticFiles;

var builder = WebApplication.CreateBuilder(args);

var legacyDbPath = RuntimePaths.ResolveDbPath(
    builder.Environment.ContentRootPath,
    Environment.GetEnvironmentVariable("DAILY_PLANNER_DB_PATH"),
    Environment.GetEnvironmentVariable("DAILY_PLANNER_DATA_DIR"));
var storageDir = Path.GetDirectoryName(legacyDbPath) ?? builder.Environment.ContentRootPath;
var authStore = new AuthStore(Path.Combine(storageDir, "accounts.db"));
var userStores = new UserStoreProvider(storageDir, legacyDbPath);
builder.Services.AddSingleton(authStore);
builder.Services.AddSingleton(userStores);

var importToken = Environment.GetEnvironmentVariable("DAILY_PLANNER_IMPORT_TOKEN");
var maxXmlMb = int.TryParse(Environment.GetEnvironmentVariable("DAILY_PLANNER_MAX_XML_MB"), out var parsedMb) ? Math.Clamp(parsedMb, 1, 100) : 8;
var maxXmlBytes = maxXmlMb * 1024L * 1024L;
var seedDemo = (Environment.GetEnvironmentVariable("DAILY_PLANNER_SEED_DEMO") ?? string.Empty).Trim().ToLowerInvariant() is "1" or "true" or "yes";

var aiSettings = AiSettings.Resolve(
    Environment.GetEnvironmentVariable("DAILY_PLANNER_OLLAMA_URL"),
    Environment.GetEnvironmentVariable("DAILY_PLANNER_OLLAMA_MODEL"));
builder.Services.AddSingleton(_ => new OllamaClient(
    new HttpClient { Timeout = TimeSpan.FromSeconds(OllamaClient.ChatTimeoutSeconds) },
    aiSettings.BaseUrl,
    aiSettings.Model));

var app = builder.Build();

var contentTypes = new FileExtensionContentTypeProvider();
contentTypes.Mappings[".webmanifest"] = "application/manifest+json";
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = contentTypes });

var api = app.MapGroup("/api");

// ---------- Konten (öffentlich) ----------

api.MapPost("/auth/register", (HttpContext ctx, AuthRequest? req, AuthStore auth, UserStoreProvider stores) =>
{
    if (req is null) return Error("JSON-Body fehlt.");
    var firstUser = auth.UserCount() == 0;
    var result = auth.Register(req.Username, req.Password);
    if (!result.Success) return Results.Json(new { error = result.Error }, statusCode: result.StatusCode);
    var user = result.Value!;
    if (firstUser) stores.ClaimLegacy(user.Id);
    var session = auth.StartSession(user.Id);
    if (session is null) return Error("Anmeldung nach Registrierung fehlgeschlagen.");
    stores.GetStore(user.Id, seedDemo, DateOnly.FromDateTime(DateTime.Now));
    SetSessionCookie(ctx, session.Token, session.ExpiresAt);
    return Results.Json(AuthResponse(session), statusCode: 201);
});

api.MapPost("/auth/login", (HttpContext ctx, AuthRequest? req, AuthStore auth, UserStoreProvider stores) =>
{
    var session = auth.Authenticate(req?.Username, req?.Password);
    if (session is null)
        return Results.Json(new { error = "Benutzername oder Passwort ist falsch." }, statusCode: 401);
    stores.GetStore(session.User.Id);
    SetSessionCookie(ctx, session.Token, session.ExpiresAt);
    return Results.Ok(AuthResponse(session));
});

api.MapPost("/auth/logout", (HttpContext ctx, AuthStore auth) =>
{
    if (ctx.Request.Cookies.TryGetValue(AuthStore.SessionCookieName, out var token)) auth.EndSession(token);
    ClearSessionCookie(ctx);
    return Results.Ok(new { ok = true });
});

api.MapGet("/auth/me", (HttpContext ctx, AuthStore auth) =>
{
    var session = ResolveSession(ctx, auth);
    return session is null
        ? Results.Json(new { error = "Nicht angemeldet." }, statusCode: 401)
        : Results.Ok(AuthResponse(session));
});

api.MapPut("/auth/profile", (HttpContext ctx, ProfileUpdateRequest? req, AuthStore auth) =>
{
    var session = ResolveSession(ctx, auth);
    if (session is null) return Results.Json(new { error = "Nicht angemeldet." }, statusCode: 401);
    if (req is null) return Error("Profil-Daten fehlen.");
    var update = new ProfileUpdate(
        req.DisplayName,
        req.Goal,
        req.FocusAreas?.Select(area => area ?? string.Empty).ToList(),
        req.Accent,
        req.Theme,
        req.CompleteOnboarding is true);
    var result = auth.UpdateProfile(session.User.Id, update);
    if (!result.Success) return Results.Json(new { error = result.Error }, statusCode: result.StatusCode);
    return Results.Ok(AuthResponse(session with { Profile = result.Value! }));
});

// ---------- Import per Token (für iOS-Kurzbefehl; Zielkonto standardmäßig das erste Konto) ----------

api.MapPost("/sleep/import", (HttpContext ctx, SleepImportRequest? req, AuthStore auth, UserStoreProvider stores) =>
{
    var denied = CheckImportAuth(ctx, importToken);
    if (denied is not null) return denied;
    var store = ResolveImportStore(ctx, auth, stores, out var storeError);
    if (store is null) return storeError!;
    if (req is null) return Error("JSON-Body fehlt.");

    var sleepValidation = SleepImportValidator.Validate(
        new SleepPayload(req.Date, req.DurationMinutes, req.AwakeMinutes, req.CoreMinutes, req.RemMinutes, req.DeepMinutes, req.Source));
    if (sleepValidation.Error is not null) return Error(sleepValidation.Error);

    ImportValidation<ValidatedHealth>? healthValidation = null;
    if (req.Steps is not null || req.WaterMl is not null || req.ActiveMinutes is not null || req.RestingHr is not null || req.WeightKg is not null)
    {
        healthValidation = HealthImportValidator.Validate(
            new HealthPayload(req.Date, req.Steps, req.WaterMl, req.ActiveMinutes, req.RestingHr, req.WeightKg, req.Source));
        if (healthValidation.Error is not null) return Error(healthValidation.Error);
    }

    var sleep = store.UpsertSleep(sleepValidation.Value!);
    HealthUpsert? health = null;
    if (healthValidation?.Value is ValidatedHealth healthValue) health = store.UpsertHealth(healthValue);
    return Results.Ok(new { sleep = sleep.Log, updated = sleep.Updated, health = health?.Log, healthUpdated = health?.Updated });
});

api.MapPost("/health/import", (HttpContext ctx, HealthImportRequest? req, AuthStore auth, UserStoreProvider stores) =>
{
    var denied = CheckImportAuth(ctx, importToken);
    if (denied is not null) return denied;
    var store = ResolveImportStore(ctx, auth, stores, out var storeError);
    if (store is null) return storeError!;
    var validation = HealthImportValidator.Validate(
        new HealthPayload(req?.Date, req?.Steps, req?.WaterMl, req?.ActiveMinutes, req?.RestingHr, req?.WeightKg, req?.Source));
    if (validation.Error is not null) return Error(validation.Error);
    var result = store.UpsertHealth(validation.Value!);
    return Results.Ok(new { health = result.Log, updated = result.Updated });
});

api.MapPost("/sleep/import-xml", async (HttpContext ctx, AuthStore auth, UserStoreProvider stores) =>
{
    var denied = CheckImportAuth(ctx, importToken);
    if (denied is not null) return denied;
    var store = ResolveImportStore(ctx, auth, stores, out var storeError);
    if (store is null) return storeError!;
    if (ctx.Request.ContentLength is long length && length > maxXmlBytes) return TooLarge(maxXmlMb);

    byte[] body;
    using (var buffer = new MemoryStream())
    {
        var chunk = new byte[81920];
        int read;
        while ((read = await ctx.Request.Body.ReadAsync(chunk, ctx.RequestAborted)) > 0)
        {
            if (buffer.Length + read > maxXmlBytes) return TooLarge(maxXmlMb);
            buffer.Write(chunk, 0, read);
        }

        body = buffer.ToArray();
    }

    if (body.Length == 0) return Error("XML-Upload ist leer.");

    AppleHealthParseResult parsed;
    try
    {
        using var stream = new MemoryStream(body);
        parsed = AppleHealthXmlParser.Parse(stream);
    }
    catch (XmlException)
    {
        return Error("XML konnte nicht gelesen werden. Bitte eine Apple-Health-export.xml ohne DTD hochladen.");
    }

    var sleepUpdated = 0;
    foreach (var sleepDay in parsed.SleepDays)
    {
        if (store.UpsertSleep(sleepDay).Updated) sleepUpdated++;
    }

    var healthUpdated = 0;
    foreach (var healthDay in parsed.HealthDays)
    {
        var result = store.UpsertHealth(new ValidatedHealth(healthDay.Date, healthDay.Steps, null, null, healthDay.RestingHr, null, "apple-health-xml"));
        if (result.Updated) healthUpdated++;
    }

    return Results.Ok(new
    {
        sleepDays = parsed.SleepDays.Count,
        sleepUpdated,
        healthDays = parsed.HealthDays.Count,
        healthUpdated,
        skippedRecords = parsed.SkippedRecords,
    });
});

// ---------- Angemeldete Endpunkte (eigenes Konto) ----------

var priv = api.MapGroup("");
priv.AddEndpointFilter(async (invocationContext, next) =>
{
    var http = invocationContext.HttpContext;
    var session = ResolveSession(http, authStore);
    if (session is null) return Results.Json(new { error = "Bitte zuerst anmelden." }, statusCode: 401);
    http.Items["daily-planner.store"] = userStores.GetStore(session.User.Id);
    return await next(invocationContext);
});

priv.MapGet("/day/{date}", (HttpContext ctx, string date) =>
    ImportRules.TryParseDate(date, out var day) ? Results.Ok(Store(ctx).GetDay(day)) : BadDate());

priv.MapGet("/week/{date}", (HttpContext ctx, string date) =>
    ImportRules.TryParseDate(date, out var day)
        ? Results.Ok(Store(ctx).GetWeek(day, DateOnly.FromDateTime(DateTime.Now)))
        : BadDate());

priv.MapPost("/tasks", (HttpContext ctx, TaskCreateRequest? req) =>
{
    if (req is null || !ImportRules.TryParseDate(req.Date, out var date)) return BadDate();
    var title = (req.Title ?? string.Empty).Trim();
    if (title.Length is 0 or > 200) return Error("Titel muss 1 bis 200 Zeichen lang sein.");
    return Results.Json(Store(ctx).AddTask(date, title), statusCode: 201);
});

priv.MapPatch("/tasks/{id:long}", (HttpContext ctx, long id, TaskPatchRequest? req) =>
{
    if (req?.Done is not bool done) return Error("Feld done (true/false) fehlt.");
    var task = Store(ctx).SetTaskDone(id, done);
    return task is null ? Results.NotFound() : Results.Ok(task);
});

priv.MapDelete("/tasks/{id:long}", (HttpContext ctx, long id) =>
    Store(ctx).DeleteTask(id) ? Results.NoContent() : Results.NotFound());

priv.MapPost("/habits", (HttpContext ctx, HabitCreateRequest? req) =>
{
    var name = (req?.Name ?? string.Empty).Trim();
    if (name.Length is 0 or > 80) return Error("Name der Box muss 1 bis 80 Zeichen lang sein.");
    try
    {
        return Results.Json(Store(ctx).AddHabit(name), statusCode: 201);
    }
    catch (InvalidOperationException ex)
    {
        return Results.Json(new { error = ex.Message }, statusCode: 409);
    }
});

priv.MapDelete("/habits/{id:long}", (HttpContext ctx, long id) =>
    Store(ctx).DeleteHabit(id) ? Results.NoContent() : Results.NotFound());

priv.MapPut("/habits/{id:long}/log", (HttpContext ctx, long id, HabitLogRequest? req) =>
{
    if (req is null || !ImportRules.TryParseDate(req.Date, out var date) || req.Done is not bool done)
        return Error("date (YYYY-MM-DD) und done (true/false) sind erforderlich.");
    return Store(ctx).SetHabitLog(id, date, done)
        ? Results.Ok(new { habitId = id, date = ImportRules.FormatDate(date), done })
        : Results.NotFound();
});

priv.MapPut("/checkins/{date}", (HttpContext ctx, string date, CheckinRequest? req) =>
{
    if (!ImportRules.TryParseDate(date, out var day)) return BadDate();
    var validation = CheckinValidator.Validate(req?.Mood, req?.Energy, req?.Stress, req?.Reflection, req?.Motivation, req?.Calmness, req?.Emotions, req?.Gratitude);
    if (validation.Error is not null) return Error(validation.Error);
    var value = validation.Value!;
    return Results.Ok(Store(ctx).SaveCheckin(day, value.Mood, value.Energy, value.Stress, value.Reflection, value.Motivation, value.Calmness, value.Emotions, value.Gratitude));
});

// ---------- Tagebuch ----------

priv.MapGet("/journal", (HttpContext ctx, int? days, string? q) =>
{
    var query = (q ?? string.Empty).Trim();
    if (query.Length > 100) return Error("Suchbegriff darf höchstens 100 Zeichen lang sein.");
    var count = Math.Clamp(days ?? 90, 1, 3650);
    return Results.Ok(Store(ctx).GetJournal(DateOnly.FromDateTime(DateTime.Now), count, query));
});

priv.MapGet("/journal/{id:long}", (HttpContext ctx, long id) =>
{
    var entry = Store(ctx).GetJournalEntry(id);
    return entry is null ? Results.NotFound() : Results.Ok(entry);
});

priv.MapPost("/journal", (HttpContext ctx, JournalRequest? req) =>
{
    var validation = JournalValidator.Validate(req?.Date, req?.Title, req?.Body, req?.Mood, req?.Tags, req?.Prompt);
    if (validation.Error is not null) return Error(validation.Error);
    return Results.Json(Store(ctx).AddJournalEntry(validation.Value!), statusCode: 201);
});

priv.MapPut("/journal/{id:long}", (HttpContext ctx, long id, JournalRequest? req) =>
{
    var validation = JournalValidator.Validate(req?.Date, req?.Title, req?.Body, req?.Mood, req?.Tags, req?.Prompt);
    if (validation.Error is not null) return Error(validation.Error);
    var entry = Store(ctx).UpdateJournalEntry(id, validation.Value!);
    return entry is null ? Results.NotFound() : Results.Ok(entry);
});

priv.MapDelete("/journal/{id:long}", (HttpContext ctx, long id) =>
    Store(ctx).DeleteJournalEntry(id) ? Results.NoContent() : Results.NotFound());

// ---------- Lebensrad ----------

priv.MapGet("/life-areas", (HttpContext ctx) =>
{
    var snapshots = Store(ctx).GetLifeAreaSnapshots(6);
    return Results.Ok(new { latest = snapshots.FirstOrDefault(), history = snapshots });
});

priv.MapPut("/life-areas/{date}", (HttpContext ctx, string date, LifeAreasRequest? req) =>
{
    if (!ImportRules.TryParseDate(date, out var day)) return BadDate();
    var (scores, error) = LifeAreaValidator.Validate(req?.Scores);
    if (error is not null || scores is null) return Error(error ?? "Ungültige Werte.");
    return Results.Ok(Store(ctx).SaveLifeAreas(day, scores));
});

priv.MapGet("/mental", (HttpContext ctx, int? days) =>
{
    var count = Math.Clamp(days ?? 30, 1, 365);
    return Results.Ok(Store(ctx).GetMental(DateOnly.FromDateTime(DateTime.Now), count));
});

priv.MapPut("/health/{date}", (HttpContext ctx, string date, HealthManualRequest? req) =>
{
    if (!ImportRules.TryParseDate(date, out var day)) return BadDate();
    var validation = HealthImportValidator.Validate(
        new HealthPayload(date, req?.Steps, req?.WaterMl, req?.ActiveMinutes, req?.RestingHr, req?.WeightKg, "manual"), "manual");
    if (validation.Error is not null) return Error(validation.Error);
    var value = validation.Value!;
    var store = Store(ctx);
    store.MergeManualHealth(day, value.Steps, value.WaterMl, value.ActiveMinutes, value.RestingHr, value.WeightKg);
    return Results.Ok(store.GetEffectiveHealth(day));
});

priv.MapPost("/sleep/manual", (HttpContext ctx, SleepManualRequest? req) =>
{
    var validation = SleepImportValidator.Validate(
        new SleepPayload(req?.Date, req?.DurationMinutes, req?.AwakeMinutes, req?.CoreMinutes, req?.RemMinutes, req?.DeepMinutes, "manual"), "manual");
    if (validation.Error is not null) return Error(validation.Error);
    return Results.Ok(Store(ctx).UpsertSleep(validation.Value!));
});

priv.MapGet("/ai/status", async (OllamaClient ai, HttpContext ctx) =>
    Results.Ok(await ai.GetStatusAsync(ctx.RequestAborted)));

priv.MapPost("/ai/chat", async (HttpContext ctx, AiChatRequest? req, OllamaClient ai) =>
{
    var today = DateOnly.FromDateTime(DateTime.Now);
    var day = today;
    if (req?.Date is not null && !ImportRules.TryParseDate(req.Date, out day)) return BadDate();

    var rawMessages = req?.Messages?.Select(message => message is null
        ? null
        : new AiChatMessage(message.Role ?? string.Empty, message.Content ?? string.Empty)).ToList();
    var validation = AiChatValidator.Validate(rawMessages);
    if (validation.Error is not null) return Error(validation.Error);

    var store = Store(ctx);
    JournalEntry? focusEntry = null;
    if (req?.JournalEntryId is long entryId)
    {
        focusEntry = store.GetJournalEntry(entryId);
        if (focusEntry is null) return Results.Json(new { error = "Tagebucheintrag nicht gefunden." }, statusCode: 404);
    }

    var journal = store.GetJournalEntries(day.AddDays(-13), day);
    var lifeAreas = store.GetLatestLifeAreas();
    var context = AiPromptBuilder.BuildContext(day, store.GetDay(day), store.GetWeek(day, today), store.GetMental(day, 30), journal, lifeAreas, focusEntry);
    try
    {
        var answer = await ai.ChatAsync(AiPromptBuilder.SystemPrompt + "\n\n" + context, validation.Messages!, ctx.RequestAborted);
        return Results.Ok(new { answer, model = ai.Model, date = ImportRules.FormatDate(day) });
    }
    catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested)
    {
        return Results.StatusCode(499);
    }
    catch (AiUnavailableException ex)
    {
        return Results.Json(new { error = ex.Message }, statusCode: ex.StatusCode);
    }
});

priv.MapGet("/export", (HttpContext ctx) =>
{
    var json = JsonSerializer.SerializeToUtf8Bytes(Store(ctx).Export(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
    var fileName = $"daily-planner-export-{DateOnly.FromDateTime(DateTime.Now):yyyy-MM-dd}.json";
    return Results.File(json, "application/json", fileName);
});

app.Run();

static PlannerStore Store(HttpContext ctx) => (PlannerStore)ctx.Items["daily-planner.store"]!;

static AuthSession? ResolveSession(HttpContext ctx, AuthStore auth)
{
    var token = ctx.Request.Cookies[AuthStore.SessionCookieName];
    return string.IsNullOrWhiteSpace(token) ? null : auth.ResolveSession(token);
}

static void SetSessionCookie(HttpContext ctx, string token, DateTimeOffset expiresAt)
{
    ctx.Response.Cookies.Append(AuthStore.SessionCookieName, token, new CookieOptions
    {
        HttpOnly = true,
        SameSite = SameSiteMode.Lax,
        Secure = ctx.Request.IsHttps,
        Path = "/",
        Expires = expiresAt,
        IsEssential = true,
    });
}

static void ClearSessionCookie(HttpContext ctx)
{
    ctx.Response.Cookies.Delete(AuthStore.SessionCookieName, new CookieOptions
    {
        HttpOnly = true,
        SameSite = SameSiteMode.Lax,
        Secure = ctx.Request.IsHttps,
        Path = "/",
    });
}

static object AuthResponse(AuthSession session) => new
{
    user = new { id = session.User.Id, username = session.User.Username, createdAt = session.User.CreatedAt },
    profile = new
    {
        displayName = session.Profile.DisplayName,
        goal = session.Profile.Goal,
        focusAreas = session.Profile.FocusAreas,
        accent = session.Profile.Accent,
        theme = session.Profile.Theme,
        onboardingDone = session.Profile.OnboardingDone,
    },
};

static PlannerStore? ResolveImportStore(HttpContext ctx, AuthStore auth, UserStoreProvider stores, out IResult? error)
{
    var requested = ctx.Request.Headers["X-Planner-User"].FirstOrDefault();
    if (!string.IsNullOrWhiteSpace(requested))
    {
        var user = auth.FindUser(requested.Trim());
        if (user is null)
        {
            error = Results.Json(new { error = $"Konto '{requested.Trim()}' nicht gefunden." }, statusCode: 404);
            return null;
        }

        error = null;
        return stores.GetStore(user.Id);
    }

    var primary = auth.GetPrimaryUser();
    if (primary is null)
    {
        error = Results.Json(new { error = "Noch kein Konto angelegt. Bitte zuerst in der App registrieren." }, statusCode: 409);
        return null;
    }

    error = null;
    return stores.GetStore(primary.Id);
}

static IResult Error(string message) => Results.Json(new { error = message }, statusCode: 400);
static IResult BadDate() => Error("Datum muss im Format YYYY-MM-DD angegeben sein.");
static IResult TooLarge(int maxMb) => Results.Json(new { error = $"Datei ist zu groß (maximal {maxMb} MB)." }, statusCode: 413);

static IResult? CheckImportAuth(HttpContext ctx, string? configuredToken)
{
    var provided = ctx.Request.Headers["X-Import-Token"].FirstOrDefault();
    if (string.IsNullOrWhiteSpace(provided))
    {
        var header = ctx.Request.Headers.Authorization.FirstOrDefault();
        if (header is not null && header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            provided = header["Bearer ".Length..].Trim();
    }

    return ImportTokenGuard.Check(provided, configuredToken) switch
    {
        ImportAuthStatus.Ok => null,
        ImportAuthStatus.Unauthorized => Results.Json(new { error = "Import-Token fehlt oder ist falsch (Header X-Import-Token oder Authorization: Bearer)." }, statusCode: 401),
        _ => Results.Json(new { error = "Import ist deaktiviert: Umgebungsvariable DAILY_PLANNER_IMPORT_TOKEN ist nicht gesetzt." }, statusCode: 503),
    };
}

public partial class Program;
