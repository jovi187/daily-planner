using System.Text.RegularExpressions;

namespace DailyPlanner.Core;

public sealed record JournalEntry(
    long Id,
    string Date,
    string Title,
    string Body,
    int? Mood,
    IReadOnlyList<string> Tags,
    string? Prompt,
    string CreatedAt,
    string UpdatedAt);

public sealed record JournalStats(
    int TotalEntries,
    int EntriesLast30,
    int CurrentStreak,
    int ActiveDaysLast30,
    int WordsLast30,
    IReadOnlyList<string> ActiveDates);

public sealed record JournalReport(
    string From,
    string To,
    string Query,
    IReadOnlyList<JournalEntry> Entries,
    JournalStats Stats);

public sealed record EmotionStat(string Emotion, int Count);

public sealed record LifeAreaSnapshot(
    string Date,
    IReadOnlyDictionary<string, int> Scores,
    double Average,
    string UpdatedAt);

public sealed record ValidatedJournal(string Date, string Title, string Body, int? Mood, IReadOnlyList<string> Tags, string? Prompt);
public sealed record JournalValidation(ValidatedJournal? Value, string? Error);

public sealed record ValidatedCheckin(
    int Mood,
    int Energy,
    int Stress,
    string? Reflection,
    int? Motivation,
    int? Calmness,
    IReadOnlyList<string> Emotions,
    string? Gratitude);
public sealed record CheckinValidation(ValidatedCheckin? Value, string? Error);

/// <summary>Feste Gefühlsauswahl für Check-ins; Schlüssel sind deutsch und werden klein gespeichert.</summary>
public static class MoodCatalog
{
    public const int MaxEmotionsPerCheckin = 5;

    public static readonly IReadOnlyList<string> Emotions =
    [
        "ruhig", "dankbar", "hoffnungsvoll", "zufrieden", "stolz", "energiegeladen", "gelassen",
        "müde", "gestresst", "überfordert", "ängstlich", "traurig", "gereizt", "einsam", "unruhig", "erschöpft",
    ];

    public static IReadOnlyList<string> Normalize(IEnumerable<string>? input, out string? error)
    {
        error = null;
        if (input is null) return Array.Empty<string>();
        var chosen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in input)
        {
            var value = (raw ?? string.Empty).Trim().ToLowerInvariant();
            if (value.Length == 0) continue;
            if (!Emotions.Contains(value))
            {
                error = $"Gefühl '{value}' ist unbekannt.";
                return Array.Empty<string>();
            }
            chosen.Add(value);
        }

        if (chosen.Count > MaxEmotionsPerCheckin)
        {
            error = $"Höchstens {MaxEmotionsPerCheckin} Gefühle auswählen.";
            return Array.Empty<string>();
        }

        return Emotions.Where(chosen.Contains).ToList();
    }
}

public static class CheckinValidator
{
    public const int MaxReflectionChars = 2000;
    public const int MaxGratitudeChars = 500;

    public static CheckinValidation Validate(
        int? mood, int? energy, int? stress, string? reflection,
        int? motivation, int? calmness, IEnumerable<string>? emotions, string? gratitude)
    {
        if (mood is not int || energy is not int || stress is not int)
            return Fail("mood, energy und stress sind erforderlich (1 bis 5).");
        if (mood is < 1 or > 5 || energy is < 1 or > 5 || stress is < 1 or > 5)
            return Fail("mood, energy und stress müssen zwischen 1 und 5 liegen.");
        if (motivation is < 1 or > 5) return Fail("motivation muss zwischen 1 und 5 liegen.");
        if (calmness is < 1 or > 5) return Fail("calmness muss zwischen 1 und 5 liegen.");

        var text = string.IsNullOrWhiteSpace(reflection) ? null : reflection.Trim();
        if (text is { Length: > MaxReflectionChars }) return Fail($"Reflexion darf höchstens {MaxReflectionChars} Zeichen lang sein.");
        var thanks = string.IsNullOrWhiteSpace(gratitude) ? null : gratitude.Trim();
        if (thanks is { Length: > MaxGratitudeChars }) return Fail($"Dankbarkeit darf höchstens {MaxGratitudeChars} Zeichen lang sein.");

        var normalizedEmotions = MoodCatalog.Normalize(emotions, out var emotionError);
        if (emotionError is not null) return Fail(emotionError);

        return new CheckinValidation(new ValidatedCheckin(mood.Value, energy.Value, stress.Value, text, motivation, calmness, normalizedEmotions, thanks), null);
    }

    private static CheckinValidation Fail(string error) => new(null, error);
}

public static partial class JournalValidator
{
    public const int MaxTitleChars = 120;
    public const int MaxBodyChars = 20000;
    public const int MaxPromptChars = 200;
    public const int MaxTags = 8;
    public const int MaxTagChars = 24;

    public static JournalValidation Validate(string? date, string? title, string? body, int? mood, IEnumerable<string>? tags, string? prompt)
    {
        if (!ImportRules.TryParseDate(date, out _)) return Fail("Datum muss im Format YYYY-MM-DD angegeben sein.");
        var cleanTitle = (title ?? string.Empty).Trim();
        if (cleanTitle.Length > MaxTitleChars) return Fail($"Titel darf höchstens {MaxTitleChars} Zeichen lang sein.");
        var cleanBody = (body ?? string.Empty).Trim();
        if (cleanBody.Length == 0) return Fail("Der Tagebucheintrag darf nicht leer sein.");
        if (cleanBody.Length > MaxBodyChars) return Fail($"Der Tagebucheintrag darf höchstens {MaxBodyChars} Zeichen lang sein.");
        if (mood is < 1 or > 5) return Fail("Stimmung muss zwischen 1 und 5 liegen.");
        var cleanPrompt = string.IsNullOrWhiteSpace(prompt) ? null : prompt.Trim();
        if (cleanPrompt is { Length: > MaxPromptChars }) return Fail($"Schreibimpuls darf höchstens {MaxPromptChars} Zeichen lang sein.");

        var cleanTags = new List<string>();
        foreach (var raw in tags ?? Array.Empty<string>())
        {
            var tag = (raw ?? string.Empty).Trim().ToLowerInvariant();
            if (tag.Length == 0) continue;
            if (tag.Length > MaxTagChars || !TagPattern().IsMatch(tag))
                return Fail($"Tag '{tag}' ist ungültig (maximal {MaxTagChars} Zeichen: Buchstaben, Ziffern, _ und -).");
            if (!cleanTags.Contains(tag)) cleanTags.Add(tag);
        }

        if (cleanTags.Count > MaxTags) return Fail($"Höchstens {MaxTags} Tags pro Eintrag.");

        return new JournalValidation(new ValidatedJournal(date!, cleanTitle, cleanBody, mood, cleanTags, cleanPrompt), null);
    }

    [GeneratedRegex(@"^[\p{L}\p{N}_-]{1,24}$")]
    private static partial Regex TagPattern();

    private static JournalValidation Fail(string error) => new(null, error);
}

public static class JournalStatsBuilder
{
    public static int CountWords(string? text) =>
        string.IsNullOrWhiteSpace(text) ? 0 : text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    public static JournalStats Build(IReadOnlyList<JournalEntry> entries, DateOnly today)
    {
        var from30 = today.AddDays(-29);
        var dated = new List<(JournalEntry Entry, DateOnly Date)>();
        foreach (var entry in entries)
        {
            if (ImportRules.TryParseDate(entry.Date, out var date)) dated.Add((entry, date));
        }

        var allDates = dated.Select(item => item.Date).ToHashSet();
        var last30 = dated.Where(item => item.Date >= from30 && item.Date <= today).ToList();
        var activeDates = last30.Select(item => item.Entry.Date).Distinct().OrderBy(value => value, StringComparer.Ordinal).ToList();
        var words = last30.Sum(item => CountWords(item.Entry.Body));
        return new JournalStats(
            entries.Count,
            last30.Count,
            PlannerStats.CurrentStreak(allDates, today),
            activeDates.Count,
            words,
            activeDates);
    }
}

/// <summary>Feste Bereiche für das Lebensrad (Selbsteinschätzung 1–10).</summary>
public static class LifeAreaCatalog
{
    public static readonly IReadOnlyList<string> Areas =
    [
        "arbeit", "beziehungen", "gesundheit", "wachstum", "freizeit", "sinn",
    ];

    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        ["arbeit"] = "Arbeit & Studium",
        ["beziehungen"] = "Beziehungen & Soziales",
        ["gesundheit"] = "Gesundheit & Energie",
        ["wachstum"] = "Lernen & Wachstum",
        ["freizeit"] = "Freizeit & Erholung",
        ["sinn"] = "Sinn & Zufriedenheit",
    };
}

public static class LifeAreaValidator
{
    public const int MinScore = 1;
    public const int MaxScore = 10;

    public static (IReadOnlyDictionary<string, int>? Scores, string? Error) Validate(IReadOnlyDictionary<string, int?>? input)
    {
        if (input is null) return (null, "scores fehlt.");
        foreach (var key in input.Keys)
        {
            if (!LifeAreaCatalog.Areas.Contains(key)) return (null, $"Unbekannter Bereich '{key}'.");
        }

        var ordered = new Dictionary<string, int>();
        foreach (var area in LifeAreaCatalog.Areas)
        {
            if (!input.TryGetValue(area, out var score) || score is null)
                return (null, "Für alle sechs Bereiche ist ein Wert nötig.");
            if (score is < MinScore or > MaxScore)
                return (null, $"Wert für '{area}' muss zwischen {MinScore} und {MaxScore} liegen.");
            ordered[area] = score.Value;
        }

        return (ordered, null);
    }

    public static double Average(IReadOnlyDictionary<string, int> scores) =>
        scores.Count == 0 ? 0 : PlannerStats.Round1(scores.Values.Average());
}
