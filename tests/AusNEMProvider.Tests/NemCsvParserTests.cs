using AusNEMProvider;

namespace AusNEMProvider.Tests;

public class NemCsvParserTests
{
    [Fact]
    public void ParseAemoDateTime_SlashFormat_ConvertsToUtc()
    {
        var result = NemCsvParser.ParseAemoDateTime("2025/01/15 14:30:00");
        // AEST is UTC+10, so 14:30 AEST = 04:30 UTC
        Assert.Equal(4, result.UtcDateTime.Hour);
        Assert.Equal(30, result.UtcDateTime.Minute);
        Assert.Equal(0, result.Offset.TotalHours);
    }

    [Fact]
    public void ParseAemoDateTime_DashFormat_ConvertsToUtc()
    {
        var result = NemCsvParser.ParseAemoDateTime("2025-01-15 14:30:00");
        Assert.Equal(4, result.UtcDateTime.Hour);
    }

    [Fact]
    public void ParseAemoDateTime_WithoutSeconds_Parses()
    {
        var result = NemCsvParser.ParseAemoDateTime("2025/06/15 08:00");
        Assert.Equal(2025, result.UtcDateTime.Year);
        Assert.Equal(6, result.UtcDateTime.Month);
    }

    [Fact]
    public void RoundToInterval_5Minutes_RoundsDown()
    {
        var dt = new DateTimeOffset(2025, 1, 15, 14, 37, 22, TimeSpan.Zero);
        var rounded = NemCsvParser.RoundToInterval(dt, 5);
        Assert.Equal(14, rounded.Hour);
        Assert.Equal(35, rounded.Minute);
        Assert.Equal(0, rounded.Second);
    }

    [Fact]
    public void RoundToInterval_AlreadyOnBoundary_Unchanged()
    {
        var dt = new DateTimeOffset(2025, 1, 15, 14, 30, 0, TimeSpan.Zero);
        var rounded = NemCsvParser.RoundToInterval(dt, 5);
        Assert.Equal(dt, rounded);
    }

    [Fact]
    public void ConvertMwhToKwh_CorrectConversion()
    {
        Assert.Equal(0.05, NemCsvParser.ConvertMwhToKwh(50.0), 6);
        Assert.Equal(-0.1, NemCsvParser.ConvertMwhToKwh(-100.0), 6);
        Assert.Equal(0, NemCsvParser.ConvertMwhToKwh(0));
    }

    [Fact]
    public void ParseDispatchCsv_ValidData_ParsesCorrectly()
    {
        var lines = new[]
        {
            "C,NEMSCO,DISPATCHPRICE",
            "I,DISPATCH,DISPATCHPRICE,1,SETTLEMENTDATE,REGIONID,INTERVENTION,RRP,TOTALDEMAND",
            "D,DISPATCH,DISPATCHPRICE,1,2025/01/15 14:30:00,SA1,0,85.50,1234.5",
            "D,DISPATCH,DISPATCHPRICE,1,2025/01/15 14:30:00,NSW1,0,72.30,5678.9",
            "D,DISPATCH,DISPATCHPRICE,1,2025/01/15 14:35:00,SA1,0,92.10,1250.0",
        };

        var records = NemCsvParser.ParseDispatchCsv(lines, "SA1");

        Assert.Equal(2, records.Count);
        Assert.Equal("SA1", records[0].RegionId);
        Assert.Equal(85.50, records[0].RegionalReferencePrice, 2);
        Assert.Equal(1234.5, records[0].TotalDemand, 1);
        Assert.Equal(92.10, records[1].RegionalReferencePrice, 2);
    }

    [Fact]
    public void ParseDispatchCsv_FiltersRegion()
    {
        var lines = new[]
        {
            "I,DISPATCH,DISPATCHPRICE,1,SETTLEMENTDATE,REGIONID,INTERVENTION,RRP,TOTALDEMAND",
            "D,DISPATCH,DISPATCHPRICE,1,2025/01/15 14:30:00,SA1,0,85.50,1234.5",
            "D,DISPATCH,DISPATCHPRICE,1,2025/01/15 14:30:00,NSW1,0,72.30,5678.9",
            "D,DISPATCH,DISPATCHPRICE,1,2025/01/15 14:30:00,VIC1,0,65.20,3456.7",
        };

        var sa = NemCsvParser.ParseDispatchCsv(lines, "SA1");
        var nsw = NemCsvParser.ParseDispatchCsv(lines, "NSW1");

        Assert.Single(sa);
        Assert.Single(nsw);
        Assert.Equal("SA1", sa[0].RegionId);
        Assert.Equal("NSW1", nsw[0].RegionId);
    }

    [Fact]
    public void ParseDispatchCsv_CaseInsensitiveRegion()
    {
        var lines = new[]
        {
            "I,DISPATCH,DISPATCHPRICE,1,SETTLEMENTDATE,REGIONID,INTERVENTION,RRP,TOTALDEMAND",
            "D,DISPATCH,DISPATCHPRICE,1,2025/01/15 14:30:00,SA1,0,85.50,1234.5",
        };

        var records = NemCsvParser.ParseDispatchCsv(lines, "sa1");
        Assert.Single(records);
    }

    [Fact]
    public void ParseDispatchCsv_NoHeader_ReturnsEmpty()
    {
        var lines = new[]
        {
            "D,DISPATCH,DISPATCHPRICE,1,2025/01/15 14:30:00,SA1,0,85.50,1234.5",
        };

        var records = NemCsvParser.ParseDispatchCsv(lines, "SA1");
        Assert.Empty(records);
    }

    [Fact]
    public void ParsePreDispatchCsv_ValidData_ParsesCorrectly()
    {
        var lines = new[]
        {
            "I,PREDISPATCH,PREDISPATCHPRICE,1,DATETIME,REGIONID,INTERVENTION,RRP,TOTALDEMAND",
            "D,PREDISPATCH,PREDISPATCHPRICE,1,2025/01/15 15:00:00,SA1,0,110.00,1300.0",
            "D,PREDISPATCH,PREDISPATCHPRICE,1,2025/01/15 15:30:00,SA1,0,95.00,1280.0",
        };

        var records = NemCsvParser.ParsePreDispatchCsv(lines, "SA1");

        Assert.Equal(2, records.Count);
        Assert.Equal(110.00, records[0].RegionalReferencePrice, 2);
        Assert.Equal(95.00, records[1].RegionalReferencePrice, 2);
    }

    [Fact]
    public void ParseDispatchCsv_QuotedFields_HandlesCorrectly()
    {
        var lines = new[]
        {
            "I,DISPATCH,DISPATCHPRICE,1,SETTLEMENTDATE,REGIONID,INTERVENTION,RRP,TOTALDEMAND",
            "D,DISPATCH,DISPATCHPRICE,1,\"2025/01/15 14:30:00\",\"SA1\",0,\"85.50\",\"1234.5\"",
        };

        var records = NemCsvParser.ParseDispatchCsv(lines, "SA1");
        Assert.Single(records);
        Assert.Equal(85.50, records[0].RegionalReferencePrice, 2);
    }

    [Fact]
    public void ParseDispatchCsv_NegativePrice_ParsesCorrectly()
    {
        var lines = new[]
        {
            "I,DISPATCH,DISPATCHPRICE,1,SETTLEMENTDATE,REGIONID,INTERVENTION,RRP,TOTALDEMAND",
            "D,DISPATCH,DISPATCHPRICE,1,2025/01/15 14:30:00,SA1,0,-50.25,1234.5",
        };

        var records = NemCsvParser.ParseDispatchCsv(lines, "SA1");
        Assert.Single(records);
        Assert.Equal(-50.25, records[0].RegionalReferencePrice, 2);
    }
}
