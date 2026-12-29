namespace DailyPlanner.Core.Tests;

public sealed class PlannerStoreTests : IDisposable
{
    private readonly string _directory;
    private readonly PlannerStore _store;
    private DateTimeOffset _now = new(2026, 12, 30, 8, 0, 0, TimeSpan.Zero);

    public PlannerStoreTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "dp-tests-" + Guid.NewGuid().ToString("N"));
        _store = new PlannerStore(Path.Combine(_directory, "test.db"), () => _now);
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
    }

    private static DateOnly D(string value) => DateOnly.ParseExact(value, "yyyy-MM-dd");

    private static ValidatedSleep Sleep(string date, int minutes, string source = "apple-watch", int? deep = null) =>
        new(date, minutes, 20, minutes - 30, 90, deep ?? 95, source);

    private static ValidatedHealth Health(string date, int? steps = null, int? water = null, int? active = null, int? rhr = null, double? weight = null, string source = "apple-watch") =>
        new(date, steps, water, active, rhr, weight, source);

    [Fact]
    public void SchlafUpsert_ProDatumUndQuelle_KeineDuplikate()
    {
        var first = _store.UpsertSleep(Sleep("2026-12-29", 450));
        _now = _now.AddMinutes(5);
        var second = _store.UpsertSleep(Sleep("2026-12-29", 470, deep: 110));
        _now = _now.AddMinutes(5);
        var otherSource = _store.UpsertSleep(Sleep("2026-12-29", 460, "manual"));

        Assert.False(first.Updated);
        Assert.True(second.Updated);
        Assert.False(otherSource.Updated);
        var logs = _store.GetSleepLogs(D("2026-12-29"));
        Assert.Equal(2, logs.Count);
        Assert.Equal(470, logs.Single(log => log.Source == "apple-watch").DurationMinutes);
        Assert.Equal(110, logs.Single(log => log.Source == "apple-watch").DeepMinutes);
        Assert.Equal(460, logs.Single(log => log.Source == "manual").DurationMinutes);
    }

    [Fact]
    public void HealthUpsert_ProDatumUndQuelle_KeineDuplikate()
    {
        var first = _store.UpsertHealth(Health("2026-12-29", steps: 8000, active: 40, rhr: 58, weight: 74.56));
        _now = _now.AddMinutes(5);
        var second = _store.UpsertHealth(Health("2026-12-29", steps: 8500, active: 45, rhr: 57));
        _now = _now.AddMinutes(5);
        var xml = _store.UpsertHealth(Health("2026-12-29", steps: 7000, source: "apple-health-xml"));

        Assert.False(first.Updated);
        Assert.Equal(74.6, first.Log.WeightKg);
        Assert.True(second.Updated);
        Assert.False(xml.Updated);
        var logs = _store.GetHealthLogs(D("2026-12-29"));
        Assert.Equal(2, logs.Count);
        var watch = logs.Single(log => log.Source == "apple-watch");
        Assert.Equal(8500, watch.Steps);
        Assert.Equal(45, watch.ActiveMinutes);
        Assert.Null(watch.WeightKg);
    }

    [Fact]
    public void ManuelleHealthEingabe_MischtSichMitImport()
    {
        _store.UpsertHealth(Health("2026-12-29", steps: 8120, active: 42, rhr: 58));
        _store.MergeManualHealth(D("2026-12-29"), null, 250, null, null, null);
        _store.MergeManualHealth(D("2026-12-29"), null, 500, null, null, null);
        _store.MergeManualHealth(D("2026-12-29"), 3000, null, null, null, 74.5);

        var effective = _store.GetEffectiveHealth(D("2026-12-29"));
        Assert.Equal(3000, effective.Steps);
        Assert.Equal(500, effective.WaterMl);
        Assert.Equal(42, effective.ActiveMinutes);
        Assert.Equal(58, effective.RestingHr);
        Assert.Equal(74.5, effective.WeightKg);
        Assert.Equal(2, _store.GetHealthLogs(D("2026-12-29")).Count);
    }

    [Fact]
    public void AufgabenUndBoxen_LassenSichAnlegenAendernLoeschen()
    {
        var task = _store.AddTask(D("2026-12-30"), "  Milch kaufen  ");
        Assert.Equal("Milch kaufen", task.Title);
        Assert.False(task.Done);
        var done = _store.SetTaskDone(task.Id, true);
        Assert.True(done!.Done);
        Assert.True(_store.DeleteTask(task.Id));
        Assert.False(_store.DeleteTask(task.Id));

        var habit = _store.AddHabit("Wasser trinken");
        Assert.Throws<InvalidOperationException>(() => _store.AddHabit("wasser trinken"));
        Assert.True(_store.SetHabitLog(habit.Id, D("2026-12-30"), true));
        Assert.True(_store.SetHabitLog(habit.Id, D("2026-12-30"), true));
        var days = _store.GetHabitDays(D("2026-12-30"));
        Assert.True(Assert.Single(days).Done);
        Assert.True(_store.SetHabitLog(habit.Id, D("2026-12-30"), false));
        Assert.False(Assert.Single(_store.GetHabitDays(D("2026-12-30"))).Done);
        Assert.False(_store.SetHabitLog(9999, D("2026-12-30"), true));
        Assert.True(_store.DeleteHabit(habit.Id));
        Assert.Empty(_store.GetHabits());
    }

    [Fact]
    public void Woche_LiefertMatrixStreaksDurchschnitteUndSummen()
    {
        // Woche: Mo 2026-12-28 bis So 2027-01-03, "heute" ist Mittwoch 2026-12-30.
        var h1 = _store.AddHabit("Wasser trinken");
        var h2 = _store.AddHabit("Bewegen");
        foreach (var date in new[] { "2026-12-26", "2026-12-27", "2026-12-28", "2026-12-29", "2026-12-30" })
            _store.SetHabitLog(h1.Id, D(date), true);
        foreach (var date in new[] { "2026-12-27", "2026-12-29" })
            _store.SetHabitLog(h2.Id, D(date), true);

        var open = _store.AddTask(D("2026-12-30"), "Offene Aufgabe heute");
        _store.AddTask(D("2026-12-30"), "Offene Aufgabe morgen");
        var doneTask = _store.AddTask(D("2026-12-28"), "Erledigte Aufgabe");
        _store.SetTaskDone(doneTask.Id, true);
        _store.AddTask(D("2027-01-05"), "Naechste Woche");

        _now = new DateTimeOffset(2026, 12, 28, 7, 0, 0, TimeSpan.Zero);
        _store.UpsertSleep(Sleep("2026-12-28", 420));
        _now = _now.AddHours(1);
        _store.UpsertSleep(Sleep("2026-12-29", 480));
        _now = _now.AddHours(1);
        _store.UpsertSleep(Sleep("2026-12-29", 500, "manual"));
        _now = _now.AddHours(1);

        _store.UpsertHealth(Health("2026-12-28", steps: 8000, active: 40, rhr: 58));
        _store.MergeManualHealth(D("2026-12-28"), null, 1000, null, null, null);
        _store.UpsertHealth(Health("2026-12-29", steps: 6000, source: "apple-health-xml"));
        _store.MergeManualHealth(D("2026-12-29"), null, 1500, null, null, null);

        _store.SaveCheckin(D("2026-12-28"), 3, 2, 4, "kurz");
        _store.SaveCheckin(D("2026-12-29"), 4, 4, 2, "gut");
        _store.SaveCheckin(D("2026-12-29"), 4, 4, 2, "gut, korrigiert");

        var week = _store.GetWeek(D("2026-12-31"), D("2026-12-30"));

        Assert.Equal("2026-12-28", week.Start);
        Assert.Equal("2027-01-03", week.End);
        Assert.Equal(7, week.Days.Count);

        var monday = week.Days[0];
        Assert.Equal(1, monday.TasksTotal);
        Assert.Equal(1, monday.TasksDone);
        Assert.Equal(1, monday.HabitsDone);
        Assert.Contains(h1.Id, monday.DoneHabitIds);
        Assert.Equal(420, monday.SleepMinutes);
        Assert.Equal(8000, monday.Steps);
        Assert.Equal(1000, monday.WaterMl);
        Assert.Equal(40, monday.ActiveMinutes);
        Assert.Equal(58, monday.RestingHr);
        Assert.Equal(3, monday.Mood);

        var tuesday = week.Days[1];
        Assert.Equal(2, tuesday.HabitsDone);
        Assert.Equal(500, tuesday.SleepMinutes);
        Assert.Equal(6000, tuesday.Steps);
        Assert.Equal(1500, tuesday.WaterMl);
        Assert.Null(tuesday.ActiveMinutes);
        Assert.Equal(4, tuesday.Energy);

        Assert.Equal(2, week.Habits.Count);
        Assert.Equal(5, week.Habits[0].CurrentStreak);
        Assert.Equal(3, week.Habits[0].DoneThisWeek);
        Assert.Equal(1, week.Habits[1].CurrentStreak);
        Assert.Equal(1, week.Habits[1].DoneThisWeek);

        Assert.Equal(0.1, week.Averages.AvgTasksDonePerDay);
        Assert.Equal(460, week.Averages.AvgSleepMinutes);
        Assert.Equal(3.5, week.Averages.AvgMood);
        Assert.Equal(3.0, week.Averages.AvgEnergy);
        Assert.Equal(3.0, week.Averages.AvgStress);
        Assert.Equal(14000, week.Averages.StepsTotal);
        Assert.Equal(2500, week.Averages.WaterMlTotal);
        Assert.Equal(40, week.Averages.ActiveMinutesTotal);
        Assert.Equal(58, week.Averages.AvgRestingHr);
        Assert.Null(week.Averages.AvgWeightKg);

        Assert.Equal(2, week.OpenTasks.Count);
        Assert.Equal(open.Id, week.OpenTasks[0].Id);
        Assert.Equal("Offene Aufgabe morgen", week.OpenTasks[1].Title);
    }

    [Fact]
    public void MentalReport_VerbindetCheckinsMitSchlaf()
    {
        _store.UpsertSleep(Sleep("2026-12-28", 400));
        _store.UpsertSleep(Sleep("2026-12-29", 520));
        _store.SaveCheckin(D("2026-12-28"), 2, 2, 4, "muede");
        _store.SaveCheckin(D("2026-12-29"), 5, 4, 2, null);

        var report = _store.GetMental(D("2026-12-30"), 30);
        Assert.Equal("2026-12-01", report.From);
        Assert.Equal(2, report.Entries.Count);
        Assert.Equal(400, report.Entries[0].SleepMinutes);
        Assert.Equal(520, report.Entries[1].SleepMinutes);
        Assert.Equal(2, report.Trend.DaysWithSleep);
        Assert.Equal(460, report.Trend.AverageSleepMinutes);
        Assert.Equal(2.0, report.Trend.AvgMoodBelow);
        Assert.Equal(5.0, report.Trend.AvgMoodAbove);
    }

    [Fact]
    public void Export_EnthaeltAlleTabellen()
    {
        _store.AddTask(D("2026-12-30"), "Aufgabe");
        var habit = _store.AddHabit("Box");
        _store.SetHabitLog(habit.Id, D("2026-12-30"), true);
        _store.UpsertSleep(Sleep("2026-12-30", 450));
        _store.UpsertHealth(Health("2026-12-30", steps: 7000, water: 500, source: "manual"));
        _store.SaveCheckin(D("2026-12-30"), 3, 3, 3, "ok");

        var export = _store.Export();
        Assert.Equal("daily-planner", export.App);
        Assert.Single(export.Tasks);
        Assert.Single(export.Habits);
        Assert.Single(export.HabitLogs);
        Assert.Single(export.SleepLogs);
        Assert.Single(export.HealthLogs);
        Assert.Single(export.Checkins);
    }

    [Fact]
    public void DemoSeed_FuelltNurLeereDatenbank()
    {
        var today = D("2026-12-30");
        Assert.True(_store.SeedDemo(today));
        var export = _store.Export();
        Assert.Equal(3, export.Habits.Count);
        Assert.Equal(4, export.Tasks.Count);
        Assert.Equal(7, export.SleepLogs.Count);
        Assert.Equal(10, export.HealthLogs.Count);
        Assert.Equal(5, export.Checkins.Count);
        Assert.NotEmpty(export.HabitLogs);
        Assert.All(export.Checkins, checkin => Assert.True(checkin.Reflection is null || checkin.Reflection.StartsWith("Demo-Notiz:")));

        Assert.False(_store.SeedDemo(today));
        Assert.Equal(4, _store.Export().Tasks.Count);
    }
}
