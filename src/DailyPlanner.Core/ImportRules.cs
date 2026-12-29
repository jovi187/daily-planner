using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace DailyPlanner.Core;

public sealed record SleepPayload(string? Date, int? DurationMinutes, int? AwakeMinutes, int? CoreMinutes, int? RemMinutes, int? DeepMinutes, string? Source);
public sealed record ValidatedSleep(string Date, int DurationMinutes, int? AwakeMinutes, int? CoreMinutes, int? RemMinutes, int? DeepMinutes, string Source);

public sealed record HealthPayload(string? Date, int? Steps, int? WaterMl, int? ActiveMinutes, int? RestingHr, double? WeightKg, string? Source);
public sealed record ValidatedHealth(string Date, int? Steps, int? WaterMl, int? ActiveMinutes, int? RestingHr, double? WeightKg, string Source);

public sealed record ImportValidation<T>(T? Value, string? Error) where T : class
{
    public static ImportValidation<T> Ok(T value) => new(value, null);
    public static ImportValidation<T> Fail(string error) => new(null, error);
}

public static partial class ImportRules
{
    public const int MaxMinutesPerDay = 1440;

    public static bool TryParseDate(string? value, out DateOnly date) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    public static string FormatDate(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string? NormalizeSource(string? source, string defaultSource)
    {
        var value = string.IsNullOrWhiteSpace(source) ? defaultSource : source.Trim().ToLowerInvariant();
        return SourcePattern().IsMatch(value) ? value : null;
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,31}$")]
    private static partial Regex SourcePattern();
}

public static class SleepImportValidator
{
    public static ImportValidation<ValidatedSleep> Validate(SleepPayload? payload, string defaultSource = "apple-watch")
    {
        if (payload is null) return ImportValidation<ValidatedSleep>.Fail("Schlafdaten fehlen.");
        if (!ImportRules.TryParseDate(payload.Date, out _)) return Fail("Datum muss im Format YYYY-MM-DD angegeben sein.");
        if (payload.DurationMinutes is not int duration || duration < 1 || duration > ImportRules.MaxMinutesPerDay)
            return Fail("durationMinutes muss zwischen 1 und 1440 liegen.");
        if (!InRange(payload.AwakeMinutes, 0, ImportRules.MaxMinutesPerDay)) return Fail("awakeMinutes muss zwischen 0 und 1440 liegen.");
        if (!InRange(payload.CoreMinutes, 0, ImportRules.MaxMinutesPerDay)) return Fail("coreMinutes muss zwischen 0 und 1440 liegen.");
        if (!InRange(payload.RemMinutes, 0, ImportRules.MaxMinutesPerDay)) return Fail("remMinutes muss zwischen 0 und 1440 liegen.");
        if (!InRange(payload.DeepMinutes, 0, ImportRules.MaxMinutesPerDay)) return Fail("deepMinutes muss zwischen 0 und 1440 liegen.");
        var source = ImportRules.NormalizeSource(payload.Source, defaultSource);
        if (source is null) return Fail("source darf nur Kleinbuchstaben, Ziffern und Bindestriche enthalten (maximal 32 Zeichen).");
        return ImportValidation<ValidatedSleep>.Ok(new ValidatedSleep(payload.Date!, duration, payload.AwakeMinutes, payload.CoreMinutes, payload.RemMinutes, payload.DeepMinutes, source));
    }

    private static bool InRange(int? value, int min, int max) => value is null || (value >= min && value <= max);
    private static ImportValidation<ValidatedSleep> Fail(string error) => ImportValidation<ValidatedSleep>.Fail(error);
}

public static class HealthImportValidator
{
    public static ImportValidation<ValidatedHealth> Validate(HealthPayload? payload, string defaultSource = "apple-watch")
    {
        if (payload is null) return Fail("Health-Daten fehlen.");
        if (!ImportRules.TryParseDate(payload.Date, out _)) return Fail("Datum muss im Format YYYY-MM-DD angegeben sein.");
        if (payload.Steps is null && payload.WaterMl is null && payload.ActiveMinutes is null && payload.RestingHr is null && payload.WeightKg is null)
            return Fail("Mindestens ein Health-Wert (steps, waterMl, activeMinutes, restingHr oder weightKg) muss angegeben sein.");
        if (payload.Steps is int steps && (steps < 0 || steps > 200_000)) return Fail("steps muss zwischen 0 und 200000 liegen.");
        if (payload.WaterMl is int water && (water < 0 || water > 10_000)) return Fail("waterMl muss zwischen 0 und 10000 liegen.");
        if (payload.ActiveMinutes is int active && (active < 0 || active > ImportRules.MaxMinutesPerDay)) return Fail("activeMinutes muss zwischen 0 und 1440 liegen.");
        if (payload.RestingHr is int rhr && (rhr < 20 || rhr > 250)) return Fail("restingHr muss zwischen 20 und 250 liegen.");
        if (payload.WeightKg is double weight && (double.IsNaN(weight) || double.IsInfinity(weight) || weight < 20 || weight > 400))
            return Fail("weightKg muss zwischen 20 und 400 liegen.");
        var source = ImportRules.NormalizeSource(payload.Source, defaultSource);
        if (source is null) return Fail("source darf nur Kleinbuchstaben, Ziffern und Bindestriche enthalten (maximal 32 Zeichen).");
        return ImportValidation<ValidatedHealth>.Ok(new ValidatedHealth(payload.Date!, payload.Steps, payload.WaterMl, payload.ActiveMinutes, payload.RestingHr, payload.WeightKg, source));
    }

    private static ImportValidation<ValidatedHealth> Fail(string error) => ImportValidation<ValidatedHealth>.Fail(error);
}

public enum ImportAuthStatus
{
    Ok = 200,
    Unauthorized = 401,
    Unavailable = 503,
}

public static class ImportTokenGuard
{
    public static ImportAuthStatus Check(string? providedToken, string? configuredToken)
    {
        if (string.IsNullOrWhiteSpace(configuredToken)) return ImportAuthStatus.Unavailable;
        if (string.IsNullOrWhiteSpace(providedToken)) return ImportAuthStatus.Unauthorized;
        var expected = Encoding.UTF8.GetBytes(configuredToken.Trim());
        var actual = Encoding.UTF8.GetBytes(providedToken.Trim());
        return expected.Length == actual.Length && CryptographicOperations.FixedTimeEquals(expected, actual)
            ? ImportAuthStatus.Ok
            : ImportAuthStatus.Unauthorized;
    }
}
