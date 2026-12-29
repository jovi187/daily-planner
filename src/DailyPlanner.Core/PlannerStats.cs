namespace DailyPlanner.Core;

public static class PlannerStats
{
    public static DateOnly StartOfWeek(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    public static double Round1(double value) => Math.Round(value, 1, MidpointRounding.AwayFromZero);

    public static double? Average(IEnumerable<int> values)
    {
        var list = values.ToList();
        return list.Count == 0 ? null : Round1(list.Average());
    }

    public static double? Average(IEnumerable<double> values)
    {
        var list = values.ToList();
        return list.Count == 0 ? null : Round1(list.Average());
    }

    public static int SleepPriority(string source) => source switch
    {
        "apple-watch" => 3,
        "manual" => 2,
        "apple-health-xml" => 1,
        _ => 0,
    };

    /// <summary>Pro Tag wird der zuletzt aktualisierte Schlafeintrag angezeigt.</summary>
    public static SleepLog? PrimarySleep(IEnumerable<SleepLog> logs) =>
        logs.OrderByDescending(log => log.ImportedAt, StringComparer.Ordinal)
            .ThenByDescending(log => SleepPriority(log.Source))
            .ThenBy(log => log.Source, StringComparer.Ordinal)
            .FirstOrDefault();

    public static int HealthPriority(string source) => source switch
    {
        "manual" => 3,
        "apple-watch" => 2,
        "apple-health-xml" => 1,
        _ => 0,
    };

    /// <summary>Führt Health-Quellen eines Tages feldweise zusammen: manuell schlägt Import, Wasser und Schritte ergänzen sich.</summary>
    public static HealthDay EffectiveHealth(DateOnly date, IEnumerable<HealthLog> logs)
    {
        var ordered = logs.OrderBy(log => HealthPriority(log.Source)).ThenBy(log => log.Source, StringComparer.Ordinal).ToList();
        int? steps = null, water = null, active = null, restingHr = null;
        double? weight = null;
        foreach (var log in ordered)
        {
            if (log.Steps is not null) steps = log.Steps;
            if (log.WaterMl is not null) water = log.WaterMl;
            if (log.ActiveMinutes is not null) active = log.ActiveMinutes;
            if (log.RestingHr is not null) restingHr = log.RestingHr;
            if (log.WeightKg is not null) weight = log.WeightKg;
        }

        return new HealthDay(ImportRules.FormatDate(date), steps, water, active, restingHr, weight);
    }

    public static int CurrentStreak(IEnumerable<DateOnly> doneDates, DateOnly today)
    {
        var set = doneDates as HashSet<DateOnly> ?? new HashSet<DateOnly>(doneDates);
        var cursor = set.Contains(today) ? today : today.AddDays(-1);
        var streak = 0;
        while (set.Contains(cursor))
        {
            streak++;
            cursor = cursor.AddDays(-1);
        }

        return streak;
    }

    public static MentalTrend BuildTrend(IReadOnlyList<MentalEntry> entries)
    {
        var withSleep = entries.Where(entry => entry.SleepMinutes is not null).ToList();
        if (withSleep.Count == 0) return new MentalTrend(0, null, 0, 0, null, null, null, null);

        var avgSleep = withSleep.Average(entry => entry.SleepMinutes!.Value);
        var below = withSleep.Where(entry => entry.SleepMinutes!.Value < avgSleep).ToList();
        var above = withSleep.Where(entry => entry.SleepMinutes!.Value >= avgSleep).ToList();
        return new MentalTrend(
            withSleep.Count,
            Round1(avgSleep),
            below.Count,
            above.Count,
            below.Count == 0 ? null : Round1(below.Average(entry => entry.Mood)),
            above.Count == 0 ? null : Round1(above.Average(entry => entry.Mood)),
            below.Count == 0 ? null : Round1(below.Average(entry => entry.Energy)),
            above.Count == 0 ? null : Round1(above.Average(entry => entry.Energy)));
    }

    public static WeekView BuildWeek(
        DateOnly start,
        DateOnly today,
        IReadOnlyList<DayTask> tasks,
        IReadOnlyList<Habit> habits,
        IReadOnlyDictionary<long, HashSet<DateOnly>> habitLogs,
        IReadOnlyList<SleepLog> sleepLogs,
        IReadOnlyList<HealthLog> healthLogs,
        IReadOnlyList<Checkin> checkins)
    {
        var end = start.AddDays(6);
        var sleepByDate = sleepLogs.GroupBy(log => log.Date).ToDictionary(group => group.Key, group => group.ToList());
        var healthByDate = healthLogs.GroupBy(log => log.Date).ToDictionary(group => group.Key, group => group.ToList());
        var checkinByDate = checkins.ToDictionary(checkin => checkin.Date);

        var days = new List<WeekDaySummary>();
        for (var offset = 0; offset < 7; offset++)
        {
            var date = start.AddDays(offset);
            var key = ImportRules.FormatDate(date);
            var dayTasks = tasks.Where(task => task.Date == key).ToList();
            var doneHabitIds = new List<long>();
            foreach (var habit in habits)
            {
                if (habitLogs.TryGetValue(habit.Id, out var dates) && dates.Contains(date)) doneHabitIds.Add(habit.Id);
            }

            var health = EffectiveHealth(date, healthByDate.TryGetValue(key, out var dayHealth) ? dayHealth : Array.Empty<HealthLog>());
            int? sleepMinutes = sleepByDate.TryGetValue(key, out var daySleep) ? PrimarySleep(daySleep)?.DurationMinutes : null;
            var checkin = checkinByDate.GetValueOrDefault(key);
            days.Add(new WeekDaySummary(
                key,
                dayTasks.Count,
                dayTasks.Count(task => task.Done),
                habits.Count,
                doneHabitIds.Count,
                doneHabitIds,
                sleepMinutes,
                health.Steps,
                health.WaterMl,
                health.ActiveMinutes,
                health.RestingHr,
                health.WeightKg,
                checkin?.Mood,
                checkin?.Energy,
                checkin?.Stress));
        }

        var habitSummaries = habits.Select(habit =>
        {
            var dates = habitLogs.TryGetValue(habit.Id, out var set) ? set : new HashSet<DateOnly>();
            var doneThisWeek = dates.Count(date => date >= start && date <= end);
            return new WeekHabitSummary(habit.Id, habit.Name, CurrentStreak(dates, today), doneThisWeek);
        }).ToList();

        var averages = new WeekAverages(
            Round1(days.Average(day => day.TasksDone)),
            Average(days.Where(day => day.SleepMinutes is not null).Select(day => day.SleepMinutes!.Value)),
            Average(days.Where(day => day.Mood is not null).Select(day => day.Mood!.Value)),
            Average(days.Where(day => day.Energy is not null).Select(day => day.Energy!.Value)),
            Average(days.Where(day => day.Stress is not null).Select(day => day.Stress!.Value)),
            days.Sum(day => day.Steps ?? 0),
            days.Sum(day => day.WaterMl ?? 0),
            days.Sum(day => day.ActiveMinutes ?? 0),
            Average(days.Where(day => day.RestingHr is not null).Select(day => (double)day.RestingHr!.Value)),
            Average(days.Where(day => day.WeightKg is not null).Select(day => day.WeightKg!.Value)));

        var openTasks = tasks.Where(task => !task.Done)
            .OrderBy(task => task.Date, StringComparer.Ordinal)
            .ThenBy(task => task.Id)
            .ToList();

        return new WeekView(ImportRules.FormatDate(start), ImportRules.FormatDate(end), days, habitSummaries, averages, openTasks);
    }
}

public static class RuntimePaths
{
    public static string? FindRepoRoot(string startDirectory)
    {
        var directory = new DirectoryInfo(Path.GetFullPath(startDirectory));
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "DailyPlanner.sln"))) return directory.FullName;
            directory = directory.Parent;
        }

        return null;
    }

    public static string ResolveDbPath(string contentRoot, string? dbPathEnv, string? dataDirEnv)
    {
        if (!string.IsNullOrWhiteSpace(dbPathEnv)) return Path.GetFullPath(dbPathEnv.Trim());
        var dataDir = !string.IsNullOrWhiteSpace(dataDirEnv)
            ? dataDirEnv.Trim()
            : Path.Combine(FindRepoRoot(contentRoot) ?? contentRoot, "runtime-data");
        return Path.GetFullPath(Path.Combine(dataDir, "daily-planner.db"));
    }
}
