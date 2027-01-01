namespace DailyPlanner.Core;

public sealed record DayTask(long Id, string Date, string Title, bool Done);
public sealed record Habit(long Id, string Name);
public sealed record HabitDay(long HabitId, string Name, bool Done);
public sealed record HabitLogEntry(long HabitId, string Date);

public sealed record SleepLog(string Date, int DurationMinutes, int? AwakeMinutes, int? CoreMinutes, int? RemMinutes, int? DeepMinutes, string Source, string ImportedAt);
public sealed record HealthLog(string Date, int? Steps, int? WaterMl, int? ActiveMinutes, int? RestingHr, double? WeightKg, string Source, string ImportedAt);
public sealed record HealthDay(string Date, int? Steps, int? WaterMl, int? ActiveMinutes, int? RestingHr, double? WeightKg);
public sealed record Checkin(string Date, int Mood, int Energy, int Stress, string? Reflection, string UpdatedAt, int? Motivation = null, int? Calmness = null, IReadOnlyList<string>? Emotions = null, string? Gratitude = null);

public sealed record DayView(string Date, IReadOnlyList<DayTask> Tasks, IReadOnlyList<HabitDay> Habits, SleepLog? Sleep, HealthDay Health, Checkin? Checkin);

public sealed record SleepUpsert(SleepLog Log, bool Updated);
public sealed record HealthUpsert(HealthLog Log, bool Updated);

public sealed record MentalEntry(string Date, int Mood, int Energy, int Stress, string? Reflection, int? SleepMinutes, int? Motivation = null, int? Calmness = null, IReadOnlyList<string>? Emotions = null, string? Gratitude = null);
public sealed record MentalTrend(int DaysWithSleep, double? AverageSleepMinutes, int BelowCount, int AboveCount, double? AvgMoodBelow, double? AvgMoodAbove, double? AvgEnergyBelow, double? AvgEnergyAbove);
public sealed record MentalReport(string From, string To, IReadOnlyList<MentalEntry> Entries, MentalTrend Trend, IReadOnlyList<EmotionStat>? Emotions = null, JournalStats? Journal = null);

public sealed record WeekDaySummary(string Date, int TasksTotal, int TasksDone, int HabitsTotal, int HabitsDone, IReadOnlyList<long> DoneHabitIds, int? SleepMinutes, int? Steps, int? WaterMl, int? ActiveMinutes, int? RestingHr, double? WeightKg, int? Mood, int? Energy, int? Stress);
public sealed record WeekHabitSummary(long HabitId, string Name, int CurrentStreak, int DoneThisWeek);
public sealed record WeekAverages(double? AvgTasksDonePerDay, double? AvgSleepMinutes, double? AvgMood, double? AvgEnergy, double? AvgStress, int StepsTotal, int WaterMlTotal, int ActiveMinutesTotal, double? AvgRestingHr, double? AvgWeightKg);
public sealed record WeekView(string Start, string End, IReadOnlyList<WeekDaySummary> Days, IReadOnlyList<WeekHabitSummary> Habits, WeekAverages Averages, IReadOnlyList<DayTask> OpenTasks);

public sealed record PlannerExport(string App, string Version, string ExportedAt, IReadOnlyList<DayTask> Tasks, IReadOnlyList<Habit> Habits, IReadOnlyList<HabitLogEntry> HabitLogs, IReadOnlyList<SleepLog> SleepLogs, IReadOnlyList<HealthLog> HealthLogs, IReadOnlyList<Checkin> Checkins, IReadOnlyList<JournalEntry>? JournalEntries = null, IReadOnlyList<LifeAreaSnapshot>? LifeAreas = null);
