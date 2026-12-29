using System.Text;
using System.Xml;

namespace DailyPlanner.Core.Tests;

public class AppleHealthXmlTests
{
    private const string SampleXml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <HealthData locale="de_AT">
          <ExportDate value="2026-12-29 12:00:00 +0100"/>
          <Record type="HKCategoryTypeIdentifierSleepAnalysis" sourceName="Apple Watch" startDate="2026-12-28 23:00:00 +0100" endDate="2026-12-28 23:15:00 +0100" value="HKCategoryValueSleepAnalysisInBed"/>
          <Record type="HKCategoryTypeIdentifierSleepAnalysis" sourceName="Apple Watch" startDate="2026-12-28 23:15:00 +0100" endDate="2026-12-29 03:15:00 +0100" value="HKCategoryValueSleepAnalysisAsleepCore"/>
          <Record type="HKCategoryTypeIdentifierSleepAnalysis" sourceName="Apple Watch" startDate="2026-12-29 03:15:00 +0100" endDate="2026-12-29 04:55:00 +0100" value="HKCategoryValueSleepAnalysisAsleepREM"/>
          <Record type="HKCategoryTypeIdentifierSleepAnalysis" sourceName="Apple Watch" startDate="2026-12-29 04:55:00 +0100" endDate="2026-12-29 06:25:00 +0100" value="HKCategoryValueSleepAnalysisAsleepDeep"/>
          <Record type="HKCategoryTypeIdentifierSleepAnalysis" sourceName="Apple Watch" startDate="2026-12-29 06:25:00 +0100" endDate="2026-12-29 06:45:00 +0100" value="HKCategoryValueSleepAnalysisAwake"/>
          <Record type="HKCategoryTypeIdentifierSleepAnalysis" sourceName="Apple Watch" startDate="2026-12-29 06:45:00 +0100" endDate="2026-12-29 07:15:00 +0100" value="HKCategoryValueSleepAnalysisAsleepCore"/>
          <Record type="HKQuantityTypeIdentifierStepCount" sourceName="iPhone" startDate="2026-12-29 08:00:00 +0100" endDate="2026-12-29 08:30:00 +0100" value="120" unit="count"/>
          <Record type="HKQuantityTypeIdentifierStepCount" sourceName="iPhone" startDate="2026-12-29 12:00:00 +0100" endDate="2026-12-29 12:30:00 +0100" value="340" unit="count"/>
          <Record type="HKQuantityTypeIdentifierStepCount" sourceName="Apple Watch" startDate="2026-12-28 18:00:00 +0100" endDate="2026-12-28 18:30:00 +0100" value="2500" unit="count"/>
          <Record type="HKQuantityTypeIdentifierRestingHeartRate" sourceName="Apple Watch" startDate="2026-12-29 00:00:00 +0100" endDate="2026-12-29 23:59:00 +0100" value="58" unit="count/min"/>
          <Record type="HKQuantityTypeIdentifierRestingHeartRate" sourceName="Apple Watch" startDate="2026-12-29 12:00:00 +0100" endDate="2026-12-29 12:01:00 +0100" value="61" unit="count/min"/>
          <Record type="HKQuantityTypeIdentifierRestingHeartRate" sourceName="Apple Watch" startDate="2026-12-28 12:00:00 +0100" endDate="2026-12-28 12:01:00 +0100" value="57" unit="count/min"/>
          <Record type="HKQuantityTypeIdentifierBodyMass" sourceName="Apple Watch" startDate="2026-12-29 07:00:00 +0100" endDate="2026-12-29 07:01:00 +0100" value="74.5" unit="kg"/>
          <Record type="HKCategoryTypeIdentifierSleepAnalysis" sourceName="Apple Watch" startDate="2026-12-27 23:00:00 +0100" endDate="2026-12-27 23:00:00 +0100" value="HKCategoryValueSleepAnalysisAsleepCore"/>
          <Record type="HKCategoryTypeIdentifierSleepAnalysis" sourceName="Apple Watch" startDate="2026-12-26 23:00:00 +0100" endDate="2026-12-26 23:30:00 +0100" value="HKCategoryValueSleepAnalysisUnknown"/>
        </HealthData>
        """;

    private static AppleHealthParseResult Parse(string xml)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return AppleHealthXmlParser.Parse(stream);
    }

    [Fact]
    public void SchaeftDenSchlafProTagUndIgnoriertInBed()
    {
        var result = Parse(SampleXml);
        var day = Assert.Single(result.SleepDays);
        Assert.Equal("2026-12-29", day.Date);
        Assert.Equal("apple-watch", day.Source);
        Assert.Equal(460, day.DurationMinutes);
        Assert.Equal(270, day.CoreMinutes);
        Assert.Equal(100, day.RemMinutes);
        Assert.Equal(90, day.DeepMinutes);
        Assert.Equal(20, day.AwakeMinutes);
    }

    [Fact]
    public void SummiertSchritteUndMitteltRuhepulsProTag()
    {
        var result = Parse(SampleXml);
        Assert.Equal(2, result.HealthDays.Count);
        var day = Assert.Single(result.HealthDays, entry => entry.Date == "2026-12-29");
        Assert.Equal(460, day.Steps);
        Assert.Equal(60, day.RestingHr);
        var previous = Assert.Single(result.HealthDays, entry => entry.Date == "2026-12-28");
        Assert.Equal(2500, previous.Steps);
        Assert.Equal(57, previous.RestingHr);
    }

    [Fact]
    public void ZaehltGueltigeUndUebersprungeneRecords()
    {
        var result = Parse(SampleXml);
        Assert.Equal(5, result.SleepRecords);
        Assert.Equal(6, result.HealthRecords);
        Assert.Equal(2, result.SkippedRecords);
    }

    [Fact]
    public void TagOhneSchritteBekommtNurRuhepuls()
    {
        const string xml = """
            <HealthData>
              <Record type="HKQuantityTypeIdentifierRestingHeartRate" startDate="2026-12-20 12:00:00 +0100" endDate="2026-12-20 12:01:00 +0100" value="55"/>
            </HealthData>
            """;
        var result = Parse(xml);
        var day = Assert.Single(result.HealthDays);
        Assert.Null(day.Steps);
        Assert.Equal(55, day.RestingHr);
    }

    [Fact]
    public void DtdWirdAbgelehnt()
    {
        const string xml = """
            <?xml version="1.0"?>
            <!DOCTYPE HealthData [<!ENTITY xxe SYSTEM "file:///etc/passwd">]>
            <HealthData><Record type="HKQuantityTypeIdentifierStepCount" startDate="2026-12-29 08:00:00 +0100" value="100&xxe;"/></HealthData>
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        Assert.Throws<XmlException>(() => AppleHealthXmlParser.Parse(stream));
    }
}
