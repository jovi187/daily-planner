using System.Text.Json;
using System.Xml;
using DailyPlanner.Api;
using DailyPlanner.Core;
using Microsoft.AspNetCore.StaticFiles;

var builder = WebApplication.CreateBuilder(args);

var dbPath = RuntimePaths.ResolveDbPath(
    builder.Environment.ContentRootPath,
    Environment.GetEnvironmentVariable("DAILY_PLANNER_DB_PATH"),
    Environment.GetEnvironmentVariable("DAILY_PLANNER_DATA_DIR"));
var store = new PlannerStore(dbPath);
builder.Services.AddSingleton(store);

var importToken = Environment.GetEnvironmentVariable("DAILY_PLANNER_IMPORT_TOKEN");
var maxXmlMb = int.TryParse(Environment.GetEnvironmentVariable("DAILY_PLANNER_MAX_XML_MB"), out var parsedMb) ? Math.Clamp(parsedMb, 1, 100) : 8;
var maxXmlBytes = maxXmlMb * 1024L * 1024L;
var seedDemo = (Environment.GetEnvironmentVariable("DAILY_PLANNER_SEED_DEMO") ?? string.Empty).Trim().ToLowerInvariant() is "1" or "true" or "yes";
if (seedDemo) store.SeedDemo(DateOnly.FromDateTime(DateTime.Now));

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

api.MapGet("/day/{date}", (string date, PlannerStore db) =>
    ImportRules.TryParseDate(date, out var day) ? Results.Ok(db.GetDay(day)) : BadDate());

api.MapGet("/week/{date}", (string date, PlannerStore db) =>
    ImportRules.TryParseDate(date, out var day)
        ? Results.Ok(db.GetWeek(day, DateOnly.FromDateTime(DateTime.Now)))
        : BadDate());

api.MapPost("/tasks", (TaskCreateRequest? req, PlannerStore db) =>
{
    if (req is null || !ImportRules.TryParseDate(req.Date, out var date)) return BadDate();
    var title = (req.Title ?? string.Empty).Trim();
    if (title.Length is 0 or > 200) return Error("Titel muss 1 bis 200 Zeichen lang sein.");
    return Results.Json(db.AddTask(date, title), statusCode: 201);
});

api.MapPatch("/tasks/{id:long}", (long id, TaskPatchRequest? req, PlannerStore db) =>
{
    if (req?.Done is not bool done) return Error("Feld done (true/false) fehlt.");
    var task = db.SetTaskDone(id, done);
    return task is null ? Results.NotFound() : Results.Ok(task);
});

api.MapDelete("/tasks/{id:long}", (long id, PlannerStore db) =>
    db.DeleteTask(id) ? Results.NoContent() : Results.NotFound());

api.MapPost("/habits", (HabitCreateRequest? req, PlannerStore db) =>
{
    var name = (req?.Name ?? string.Empty).Trim();
    if (name.Length is 0 or > 80) return Error("Name der Box muss 1 bis 80 Zeichen lang sein.");
    try
    {
        return Results.Json(db.AddHabit(name), statusCode: 201);
    }
    catch (InvalidOperationException ex)
    {
        return Results.Json(new { error = ex.Message }, statusCode: 409);
    }
});

api.MapDelete("/habits/{id:long}", (long id, PlannerStore db) =>
    db.DeleteHabit(id) ? Results.NoContent() : Results.NotFound());

api.MapPut("/habits/{id:long}/log", (long id, HabitLogRequest? req, PlannerStore db) =>
{
    if (req is null || !ImportRules.TryParseDate(req.Date, out var date) || req.Done is not bool done)
        return Error("date (YYYY-MM-DD) und done (true/false) sind erforderlich.");
    return db.SetHabitLog(id, date, done)
        ? Results.Ok(new { habitId = id, date = ImportRules.FormatDate(date), done })
        : Results.NotFound();
});

api.MapPut("/checkins/{date}", (string date, CheckinRequest? req, PlannerStore db) =>
{
    if (!ImportRules.TryParseDate(date, out var day)) return BadDate();
    if (req?.Mood is not int mood || req.Energy is not int energy || req.Stress is not int stress)
        return Error("mood, energy und stress sind erforderlich (1 bis 5).");
    if (mood is < 1 or > 5 || energy is < 1 or > 5 || stress is < 1 or > 5) return Error("mood, energy und stress müssen zwischen 1 und 5 liegen.");
    var reflection = string.IsNullOrWhiteSpace(req.Reflection) ? null : req.Reflection.Trim();
    if (reflection is { Length: > 2000 }) return Error("Reflexion darf höchstens 2000 Zeichen lang sein.");
    return Results.Ok(db.SaveCheckin(day, mood, energy, stress, reflection));
});

api.MapGet("/mental", (int? days, PlannerStore db) =>
{
    var count = Math.Clamp(days ?? 30, 1, 365);
    return Results.Ok(db.GetMental(DateOnly.FromDateTime(DateTime.Now), count));
});

api.MapPut("/health/{date}", (string date, HealthManualRequest? req, PlannerStore db) =>
{
    if (!ImportRules.TryParseDate(date, out var day)) return BadDate();
    var validation = HealthImportValidator.Validate(
        new HealthPayload(date, req?.Steps, req?.WaterMl, req?.ActiveMinutes, req?.RestingHr, req?.WeightKg, "manual"), "manual");
    if (validation.Error is not null) return Error(validation.Error);
    var value = validation.Value!;
    db.MergeManualHealth(day, value.Steps, value.WaterMl, value.ActiveMinutes, value.RestingHr, value.WeightKg);
    return Results.Ok(db.GetEffectiveHealth(day));
});

api.MapPost("/sleep/manual", (SleepManualRequest? req, PlannerStore db) =>
{
    var validation = SleepImportValidator.Validate(
        new SleepPayload(req?.Date, req?.DurationMinutes, req?.AwakeMinutes, req?.CoreMinutes, req?.RemMinutes, req?.DeepMinutes, "manual"), "manual");
    if (validation.Error is not null) return Error(validation.Error);
    return Results.Ok(db.UpsertSleep(validation.Value!));
});

api.MapPost("/sleep/import", (HttpContext ctx, SleepImportRequest? req, PlannerStore db) =>
{
    var denied = CheckImportAuth(ctx, importToken);
    if (denied is not null) return denied;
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

    var sleep = db.UpsertSleep(sleepValidation.Value!);
    HealthUpsert? health = null;
    if (healthValidation?.Value is ValidatedHealth healthValue) health = db.UpsertHealth(healthValue);
    return Results.Ok(new { sleep = sleep.Log, updated = sleep.Updated, health = health?.Log, healthUpdated = health?.Updated });
});

api.MapPost("/health/import", (HttpContext ctx, HealthImportRequest? req, PlannerStore db) =>
{
    var denied = CheckImportAuth(ctx, importToken);
    if (denied is not null) return denied;
    var validation = HealthImportValidator.Validate(
        new HealthPayload(req?.Date, req?.Steps, req?.WaterMl, req?.ActiveMinutes, req?.RestingHr, req?.WeightKg, req?.Source));
    if (validation.Error is not null) return Error(validation.Error);
    var result = db.UpsertHealth(validation.Value!);
    return Results.Ok(new { health = result.Log, updated = result.Updated });
});

api.MapPost("/sleep/import-xml", async (HttpContext ctx, PlannerStore db) =>
{
    var denied = CheckImportAuth(ctx, importToken);
    if (denied is not null) return denied;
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
        if (db.UpsertSleep(sleepDay).Updated) sleepUpdated++;
    }

    var healthUpdated = 0;
    foreach (var healthDay in parsed.HealthDays)
    {
        var result = db.UpsertHealth(new ValidatedHealth(healthDay.Date, healthDay.Steps, null, null, healthDay.RestingHr, null, "apple-health-xml"));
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

api.MapGet("/ai/status", async (OllamaClient ai, HttpContext ctx) =>
    Results.Ok(await ai.GetStatusAsync(ctx.RequestAborted)));

api.MapPost("/ai/chat", async (HttpContext ctx, AiChatRequest? req, PlannerStore db, OllamaClient ai) =>
{
    var today = DateOnly.FromDateTime(DateTime.Now);
    var day = today;
    if (req?.Date is not null && !ImportRules.TryParseDate(req.Date, out day)) return BadDate();

    var rawMessages = req?.Messages?.Select(message => message is null
        ? null
        : new AiChatMessage(message.Role ?? string.Empty, message.Content ?? string.Empty)).ToList();
    var validation = AiChatValidator.Validate(rawMessages);
    if (validation.Error is not null) return Error(validation.Error);

    var context = AiPromptBuilder.BuildContext(day, db.GetDay(day), db.GetWeek(day, today), db.GetMental(day, 30));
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

api.MapGet("/export", (PlannerStore db) =>
{
    var json = JsonSerializer.SerializeToUtf8Bytes(db.Export(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
    var fileName = $"daily-planner-export-{DateOnly.FromDateTime(DateTime.Now):yyyy-MM-dd}.json";
    return Results.File(json, "application/json", fileName);
});

app.Run();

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
