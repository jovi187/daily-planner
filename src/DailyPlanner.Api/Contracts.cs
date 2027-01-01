namespace DailyPlanner.Api;

public sealed record TaskCreateRequest(string? Date, string? Title);
public sealed record TaskPatchRequest(bool? Done);
public sealed record HabitCreateRequest(string? Name);
public sealed record HabitLogRequest(string? Date, bool? Done);
public sealed record CheckinRequest(int? Mood, int? Energy, int? Stress, string? Reflection, int? Motivation = null, int? Calmness = null, IReadOnlyList<string>? Emotions = null, string? Gratitude = null);
public sealed record HealthManualRequest(int? Steps, int? WaterMl, int? ActiveMinutes, int? RestingHr, double? WeightKg);
public sealed record SleepManualRequest(string? Date, int? DurationMinutes, int? AwakeMinutes, int? CoreMinutes, int? RemMinutes, int? DeepMinutes);
public sealed record SleepImportRequest(string? Date, int? DurationMinutes, int? AwakeMinutes, int? CoreMinutes, int? RemMinutes, int? DeepMinutes, string? Source, int? Steps, int? WaterMl, int? ActiveMinutes, int? RestingHr, double? WeightKg);
public sealed record HealthImportRequest(string? Date, int? Steps, int? WaterMl, int? ActiveMinutes, int? RestingHr, double? WeightKg, string? Source);
public sealed record AiChatMessageRequest(string? Role, string? Content);
public sealed record AiChatRequest(string? Date, IReadOnlyList<AiChatMessageRequest?>? Messages, long? JournalEntryId = null);
public sealed record JournalRequest(string? Date, string? Title, string? Body, int? Mood, IReadOnlyList<string>? Tags, string? Prompt);
public sealed record LifeAreasRequest(Dictionary<string, int?>? Scores);
public sealed record AuthRequest(string? Username, string? Password);
public sealed record ProfileUpdateRequest(string? DisplayName, string? Goal, IReadOnlyList<string?>? FocusAreas, string? Accent, string? Theme, bool? CompleteOnboarding);
