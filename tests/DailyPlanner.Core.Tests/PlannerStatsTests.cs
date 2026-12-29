namespace DailyPlanner.Core.Tests;

public class PlannerStatsTests
{
    private static DateOnly D(string value) => DateOnly.ParseExact(value, "yyyy-MM-dd");

    [Fact]
    public void StartOfWeek_LiefertMontag()
    {
        Assert.Equal(D("2026-12-28"), PlannerStats.StartOfWeek(D("2026-12-29")));
        Assert.Equal(D("2026-12-28"), PlannerStats.StartOfWeek(D("2027-01-03")));
        Assert.Equal(D("2026-12-28"), PlannerStats.StartOfWeek(D("2026-12-28")));
    }

    [Fact]
    public void Streak_ZaehltAbHeuteOderGestern()
    {
        var today = D("2026-12-30");
        var done = new[] { D("2026-12-28"), D("2026-12-29"), D("2026-12-30") };
        Assert.Equal(3, PlannerStats.CurrentStreak(done, today));
        Assert.Equal(2, PlannerStats.CurrentStreak(new[] { D("2026-12-28"), D("2026-12-29") }, today));
        Assert.Equal(0, PlannerStats.CurrentStreak(new[] { D("2026-12-27"), D("2026-12-28") }, today));
        Assert.Equal(0, PlannerStats.CurrentStreak(Array.Empty<DateOnly>(), today));
    }

    [Fact]
    public void PrimarySleep_NimmtDenZuletztAktualisiertenEintrag()
    {
        var logs = new[]
        {
            new SleepLog("2026-12-28", 420, null, null, null, null, "apple-watch", "2026-12-28T07:00:00Z"),
            new SleepLog("2026-12-28", 500, null, null, null, null, "manual", "2026-12-28T09:00:00Z"),
        };
        Assert.Equal(500, PlannerStats.PrimarySleep(logs)!.DurationMinutes);
    }

    [Fact]
    public void EffectiveHealth_FuehrtQuellenFeldweiseZusammen()
    {
        var logs = new[]
        {
            new HealthLog("2026-12-29", 8120, null, 42, 58, 74.5, "apple-watch", "2026-12-29T07:00:00Z"),
            new HealthLog("2026-12-29", null, 250, null, null, null, "manual", "2026-12-29T09:00:00Z"),
            new HealthLog("2026-12-29", 9000, null, null, null, null, "apple-health-xml", "2026-12-29T10:00:00Z"),
        };
        var health = PlannerStats.EffectiveHealth(D("2026-12-29"), logs);
        Assert.Equal(8120, health.Steps);
        Assert.Equal(250, health.WaterMl);
        Assert.Equal(42, health.ActiveMinutes);
        Assert.Equal(58, health.RestingHr);
        Assert.Equal(74.5, health.WeightKg);
    }

    [Fact]
    public void EffectiveHealth_ManuellSchlaegtImport()
    {
        var logs = new[]
        {
            new HealthLog("2026-12-29", 8120, 1500, null, null, null, "apple-watch", "2026-12-29T07:00:00Z"),
            new HealthLog("2026-12-29", 5000, 1750, null, null, null, "manual", "2026-12-29T09:00:00Z"),
        };
        var health = PlannerStats.EffectiveHealth(D("2026-12-29"), logs);
        Assert.Equal(5000, health.Steps);
        Assert.Equal(1750, health.WaterMl);
    }

    [Fact]
    public void Trend_VergleichtKuerzereUndLaengereNaechte()
    {
        var entries = new List<MentalEntry>
        {
            new("2026-12-26", 2, 2, 4, null, 400),
            new("2026-12-27", 3, 3, 3, null, 420),
            new("2026-12-28", 4, 4, 2, null, 500),
            new("2026-12-29", 5, 4, 2, null, 520),
            new("2026-12-30", 3, 3, 3, null, null),
        };
        var trend = PlannerStats.BuildTrend(entries);
        Assert.Equal(4, trend.DaysWithSleep);
        Assert.Equal(460, trend.AverageSleepMinutes);
        Assert.Equal(2, trend.BelowCount);
        Assert.Equal(2, trend.AboveCount);
        Assert.Equal(2.5, trend.AvgMoodBelow);
        Assert.Equal(4.5, trend.AvgMoodAbove);
        Assert.Equal(2.5, trend.AvgEnergyBelow);
        Assert.Equal(4.0, trend.AvgEnergyAbove);
    }

    [Fact]
    public void Trend_OhneSchlafdaten_LiefertLeereWerte()
    {
        var trend = PlannerStats.BuildTrend(new List<MentalEntry> { new("2026-12-30", 3, 3, 3, null, null) });
        Assert.Equal(0, trend.DaysWithSleep);
        Assert.Null(trend.AverageSleepMinutes);
    }

    [Fact]
    public void Average_RundetAufEineNachkommastelle()
    {
        Assert.Null(PlannerStats.Average(Array.Empty<int>()));
        Assert.Equal(3.7, PlannerStats.Average(new[] { 3, 4, 4 }));
    }

    [Fact]
    public void RuntimePaths_FindetRepoWurzelUndDbPfad()
    {
        var root = Path.Combine(Path.GetTempPath(), "dp-paths-" + Guid.NewGuid().ToString("N"));
        var nested = Path.Combine(root, "src", "App", "bin");
        Directory.CreateDirectory(nested);
        try
        {
            File.WriteAllText(Path.Combine(root, "DailyPlanner.sln"), string.Empty);
            Assert.Equal(root, RuntimePaths.FindRepoRoot(nested));
            Assert.Equal(Path.Combine(root, "runtime-data", "daily-planner.db"), RuntimePaths.ResolveDbPath(nested, null, null));
            Assert.Equal(Path.GetFullPath(Path.Combine(root, "custom.db")), RuntimePaths.ResolveDbPath(nested, Path.Combine(root, "custom.db"), null));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
