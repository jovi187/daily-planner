namespace DailyPlanner.Core.Tests;

public class SleepImportValidatorTests
{
    [Fact]
    public void GueltigerPayload_SetztStandardquelle()
    {
        var result = SleepImportValidator.Validate(new SleepPayload("2026-12-29", 455, 20, 240, 95, 100, null));
        Assert.Null(result.Error);
        var value = Assert.IsType<ValidatedSleep>(result.Value);
        Assert.Equal("apple-watch", value.Source);
        Assert.Equal(455, value.DurationMinutes);
        Assert.Equal(100, value.DeepMinutes);
    }

    [Theory]
    [InlineData(null, 450)]
    [InlineData("29.12.2026", 450)]
    [InlineData("2026-12-29", 0)]
    [InlineData("2026-12-29", 1441)]
    public void UngueltigesDatumOderDauer_WirdAbgelehnt(string? date, int duration)
    {
        var result = SleepImportValidator.Validate(new SleepPayload(date, duration, null, null, null, null, null));
        Assert.NotNull(result.Error);
        Assert.Null(result.Value);
    }

    [Fact]
    public void PhaseAusserhalbDesBereichs_WirdAbgelehnt()
    {
        var result = SleepImportValidator.Validate(new SleepPayload("2026-12-29", 450, 1500, null, null, null, null));
        Assert.NotNull(result.Error);
    }

    [Theory]
    [InlineData("Apple Watch")]
    [InlineData("apple_watch")]
    [InlineData("-watch")]
    public void UngueltigeQuelle_WirdAbgelehnt(string source)
    {
        var result = SleepImportValidator.Validate(new SleepPayload("2026-12-29", 450, null, null, null, null, source));
        Assert.NotNull(result.Error);
    }
}

public class HealthImportValidatorTests
{
    [Fact]
    public void GueltigerPayload_SetztStandardquelle()
    {
        var result = HealthImportValidator.Validate(new HealthPayload("2026-12-29", 8120, 1500, 42, 58, 74.5, null));
        Assert.Null(result.Error);
        var value = Assert.IsType<ValidatedHealth>(result.Value);
        Assert.Equal("apple-watch", value.Source);
        Assert.Equal(8120, value.Steps);
        Assert.Equal(74.5, value.WeightKg);
    }

    [Fact]
    public void LeererPayload_WirdAbgelehnt()
    {
        var result = HealthImportValidator.Validate(new HealthPayload("2026-12-29", null, null, null, null, null, null));
        Assert.Equal("Mindestens ein Health-Wert (steps, waterMl, activeMinutes, restingHr oder weightKg) muss angegeben sein.", result.Error);
    }

    [Theory]
    [InlineData(-1, 20, 58, 74.0)]
    [InlineData(200001, 20, 58, 74.0)]
    [InlineData(1000, 10001, 58, 74.0)]
    [InlineData(1000, 20, 1441, 74.0)]
    [InlineData(1000, 20, 19, 74.0)]
    [InlineData(1000, 20, 251, 74.0)]
    [InlineData(1000, 20, 58, 19.9)]
    [InlineData(1000, 20, 58, 400.1)]
    public void WerteAusserhalbDesBereichs_WerdenAbgelehnt(int steps, int active, int rhr, double weight)
    {
        var result = HealthImportValidator.Validate(new HealthPayload("2026-12-29", steps, null, active, rhr, weight, "manual"));
        Assert.NotNull(result.Error);
        Assert.Null(result.Value);
    }

    [Fact]
    public void UngueltigesDatum_WirdAbgelehnt()
    {
        var result = HealthImportValidator.Validate(new HealthPayload("2026-13-01", 5000, null, null, null, null, null));
        Assert.NotNull(result.Error);
    }
}

public class ImportTokenGuardTests
{
    [Fact]
    public void OhneKonfiguriertesToken_Meldet503()
    {
        Assert.Equal(ImportAuthStatus.Unavailable, ImportTokenGuard.Check("egal", null));
        Assert.Equal(ImportAuthStatus.Unavailable, ImportTokenGuard.Check("egal", "   "));
        Assert.Equal(503, (int)ImportAuthStatus.Unavailable);
    }

    [Fact]
    public void FehlendesOderFalschesToken_Meldet401()
    {
        Assert.Equal(ImportAuthStatus.Unauthorized, ImportTokenGuard.Check(null, "geheim-123"));
        Assert.Equal(ImportAuthStatus.Unauthorized, ImportTokenGuard.Check("falsch", "geheim-123"));
        Assert.Equal(401, (int)ImportAuthStatus.Unauthorized);
    }

    [Fact]
    public void PassendesToken_IstErlaubt()
    {
        Assert.Equal(ImportAuthStatus.Ok, ImportTokenGuard.Check("geheim-123", "geheim-123"));
        Assert.Equal(200, (int)ImportAuthStatus.Ok);
    }
}
