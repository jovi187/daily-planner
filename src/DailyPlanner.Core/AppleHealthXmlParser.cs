using System.Globalization;
using System.Xml;

namespace DailyPlanner.Core;

public sealed record XmlHealthDay(string Date, int? Steps, int? RestingHr);
public sealed record AppleHealthParseResult(IReadOnlyList<ValidatedSleep> SleepDays, IReadOnlyList<XmlHealthDay> HealthDays, int SleepRecords, int HealthRecords, int SkippedRecords);

/// <summary>
/// Liest eine Apple-Health-export.xml ohne DTD/XXE und aggregiert nur Schlaf-, Schritte- und Ruhepuls-Records pro Tag.
/// </summary>
public static class AppleHealthXmlParser
{
    private const string SleepType = "HKCategoryTypeIdentifierSleepAnalysis";
    private const string StepsType = "HKQuantityTypeIdentifierStepCount";
    private const string RestingHrType = "HKQuantityTypeIdentifierRestingHeartRate";

    private sealed class SleepAccumulator
    {
        public int Total;
        public int Awake;
        public int Core;
        public int Rem;
        public int Deep;
    }

    public static AppleHealthParseResult Parse(Stream xml)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            IgnoreWhitespace = true,
        };

        var sleepByDay = new Dictionary<string, SleepAccumulator>(StringComparer.Ordinal);
        var stepsByDay = new Dictionary<string, double>(StringComparer.Ordinal);
        var rhrByDay = new Dictionary<string, (double Sum, int Count)>(StringComparer.Ordinal);
        int sleepRecords = 0, healthRecords = 0, skipped = 0;

        using (var reader = XmlReader.Create(xml, settings))
        {
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "Record") continue;

                var type = reader.GetAttribute("type");
                if (type == SleepType)
                {
                    if (!TryParseHealthDate(reader.GetAttribute("startDate"), out var start) ||
                        !TryParseHealthDate(reader.GetAttribute("endDate"), out var end) ||
                        end <= start)
                    {
                        skipped++;
                        continue;
                    }

                    var minutes = (int)Math.Round((end - start).TotalMinutes, MidpointRounding.AwayFromZero);
                    if (minutes <= 0)
                    {
                        skipped++;
                        continue;
                    }

                    var stage = ClassifySleepValue(reader.GetAttribute("value") ?? string.Empty);
                    if (stage == SleepStage.InBed) continue;
                    if (stage == SleepStage.Unknown)
                    {
                        skipped++;
                        continue;
                    }

                    var day = end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    if (!sleepByDay.TryGetValue(day, out var acc))
                    {
                        acc = new SleepAccumulator();
                        sleepByDay[day] = acc;
                    }

                    switch (stage)
                    {
                        case SleepStage.Awake: acc.Awake += minutes; break;
                        case SleepStage.Core: acc.Core += minutes; acc.Total += minutes; break;
                        case SleepStage.Rem: acc.Rem += minutes; acc.Total += minutes; break;
                        case SleepStage.Deep: acc.Deep += minutes; acc.Total += minutes; break;
                        default: acc.Total += minutes; break;
                    }

                    sleepRecords++;
                }
                else if (type == StepsType)
                {
                    if (!TryParseHealthDate(reader.GetAttribute("startDate"), out var start) ||
                        !TryParseDouble(reader.GetAttribute("value"), out var value) || value < 0)
                    {
                        skipped++;
                        continue;
                    }

                    var day = start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    stepsByDay[day] = stepsByDay.GetValueOrDefault(day) + value;
                    healthRecords++;
                }
                else if (type == RestingHrType)
                {
                    if (!TryParseHealthDate(reader.GetAttribute("startDate"), out var start) ||
                        !TryParseDouble(reader.GetAttribute("value"), out var value) || value <= 0 || value > 300)
                    {
                        skipped++;
                        continue;
                    }

                    var day = start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    var current = rhrByDay.GetValueOrDefault(day);
                    rhrByDay[day] = (current.Sum + value, current.Count + 1);
                    healthRecords++;
                }
            }
        }

        var sleepDays = new List<ValidatedSleep>();
        foreach (var (day, acc) in sleepByDay.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (acc.Total < 1 || acc.Total > ImportRules.MaxMinutesPerDay)
            {
                skipped++;
                continue;
            }

            var payload = new SleepPayload(day, acc.Total, acc.Awake > 0 ? acc.Awake : null, acc.Core > 0 ? acc.Core : null,
                acc.Rem > 0 ? acc.Rem : null, acc.Deep > 0 ? acc.Deep : null, "apple-watch");
            var validated = SleepImportValidator.Validate(payload, "apple-watch");
            if (validated.Value is null)
            {
                skipped++;
                continue;
            }

            sleepDays.Add(validated.Value);
        }

        var healthDays = new List<XmlHealthDay>();
        foreach (var day in stepsByDay.Keys.Union(rhrByDay.Keys).OrderBy(key => key, StringComparer.Ordinal))
        {
            int? steps = null;
            if (stepsByDay.TryGetValue(day, out var rawSteps))
            {
                var rounded = (int)Math.Round(rawSteps, MidpointRounding.AwayFromZero);
                if (rounded is >= 0 and <= 200_000) steps = rounded;
                else skipped++;
            }

            int? restingHr = null;
            if (rhrByDay.TryGetValue(day, out var rawRhr))
            {
                var avg = rawRhr.Sum / rawRhr.Count;
                if (avg is >= 20 and <= 250) restingHr = (int)Math.Round(avg, MidpointRounding.AwayFromZero);
                else skipped++;
            }

            if (steps is null && restingHr is null)
            {
                skipped++;
                continue;
            }

            healthDays.Add(new XmlHealthDay(day, steps, restingHr));
        }

        return new AppleHealthParseResult(sleepDays, healthDays, sleepRecords, healthRecords, skipped);
    }

    private enum SleepStage
    {
        Unknown,
        Awake,
        Core,
        Rem,
        Deep,
        AsleepUnspecified,
        InBed,
    }

    private static SleepStage ClassifySleepValue(string value) => value switch
    {
        "HKCategoryValueSleepAnalysisAwake" => SleepStage.Awake,
        "HKCategoryValueSleepAnalysisAsleepCore" => SleepStage.Core,
        "HKCategoryValueSleepAnalysisAsleepREM" => SleepStage.Rem,
        "HKCategoryValueSleepAnalysisAsleepDeep" => SleepStage.Deep,
        "HKCategoryValueSleepAnalysisAsleep" or "HKCategoryValueSleepAnalysisAsleepUnspecified" => SleepStage.AsleepUnspecified,
        "HKCategoryValueSleepAnalysisInBed" => SleepStage.InBed,
        _ => SleepStage.Unknown,
    };

    private static bool TryParseDouble(string? text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    internal static bool TryParseHealthDate(string? text, out DateTimeOffset result)
    {
        result = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var value = text.Trim();
        // Apple Health schreibt Offsets wie "+0100"; TryParseExact erwartet "+01:00".
        if (value.Length >= 5 && (value[^5] == '+' || value[^5] == '-') &&
            char.IsDigit(value[^4]) && char.IsDigit(value[^3]) && char.IsDigit(value[^2]) && char.IsDigit(value[^1]))
        {
            value = value[..^2] + ":" + value[^2..];
        }

        return DateTimeOffset.TryParseExact(value, "yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture, DateTimeStyles.None, out result)
            || DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out result);
    }
}
