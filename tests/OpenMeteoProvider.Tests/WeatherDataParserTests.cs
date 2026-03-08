using OpenMeteoProvider;

namespace OpenMeteoProvider.Tests;

public class WeatherDataParserTests
{
    [Fact]
    public void ParseOpenMeteoResponse_ValidJson_ParsesCorrectly()
    {
        var json = """
        {
            "hourly": {
                "time": ["2025-01-15T00:00", "2025-01-15T01:00", "2025-01-15T02:00"],
                "temperature_2m": [18.5, 17.2, 16.8],
                "cloud_cover": [30, 65, 90],
                "rain": [0.0, 0.0, 0.5]
            }
        }
        """;

        var records = WeatherDataParser.ParseOpenMeteoResponse(json);

        Assert.Equal(3, records.Length);
        Assert.Equal(18.5, records[0].TemperatureCelsius);
        Assert.Equal(30, records[0].CloudCoverPercent);
        Assert.False(records[0].IsRaining);
        Assert.Equal(16.8, records[2].TemperatureCelsius);
        Assert.True(records[2].IsRaining); // 0.5 > 0.1
    }

    [Fact]
    public void ParseOpenMeteoResponse_NullValues_UsesDefaults()
    {
        var json = """
        {
            "hourly": {
                "time": ["2025-01-15T00:00"],
                "temperature_2m": [null],
                "cloud_cover": [null],
                "rain": [null]
            }
        }
        """;

        var records = WeatherDataParser.ParseOpenMeteoResponse(json);

        Assert.Single(records);
        Assert.Equal(20, records[0].TemperatureCelsius); // default
        Assert.Equal(50, records[0].CloudCoverPercent);   // default
        Assert.False(records[0].IsRaining);
        Assert.Equal(0, records[0].RainfallMm);
    }

    [Fact]
    public void ParseOpenMeteoResponse_NoHourlyProperty_ReturnsEmpty()
    {
        var json = """{ "daily": {} }""";
        var records = WeatherDataParser.ParseOpenMeteoResponse(json);
        Assert.Empty(records);
    }

    [Fact]
    public void ParseOpenMeteoResponse_RainfallThreshold()
    {
        var json = """
        {
            "hourly": {
                "time": ["2025-01-15T00:00", "2025-01-15T01:00", "2025-01-15T02:00"],
                "temperature_2m": [20, 20, 20],
                "cloud_cover": [50, 50, 50],
                "rain": [0.0, 0.1, 0.2]
            }
        }
        """;

        var records = WeatherDataParser.ParseOpenMeteoResponse(json);

        Assert.False(records[0].IsRaining); // 0.0 <= 0.1
        Assert.False(records[1].IsRaining); // 0.1 <= 0.1 (not strictly greater)
        Assert.True(records[2].IsRaining);  // 0.2 > 0.1
    }

    [Fact]
    public void GetHourIndex_FirstHourOfMonth_ReturnsZero()
    {
        var timestamp = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        Assert.Equal(0, WeatherDataParser.GetHourIndex(timestamp));
    }

    [Fact]
    public void GetHourIndex_SecondDay_Returns24()
    {
        var timestamp = new DateTimeOffset(2025, 1, 2, 0, 0, 0, TimeSpan.Zero);
        Assert.Equal(24, WeatherDataParser.GetHourIndex(timestamp));
    }

    [Fact]
    public void GetHourIndex_WithMinutes_TruncatesToHour()
    {
        var timestamp = new DateTimeOffset(2025, 1, 1, 3, 45, 0, TimeSpan.Zero);
        Assert.Equal(3, WeatherDataParser.GetHourIndex(timestamp));
    }

    [Fact]
    public void InterpolateRecord_OnTheHour_ReturnsCurrent()
    {
        var records = new[]
        {
            new WeatherRecord { Timestamp = DateTimeOffset.UtcNow, TemperatureCelsius = 20, CloudCoverPercent = 30 },
            new WeatherRecord { Timestamp = DateTimeOffset.UtcNow.AddHours(1), TemperatureCelsius = 25, CloudCoverPercent = 60 },
        };

        var timestamp = new DateTimeOffset(2025, 1, 1, 5, 0, 0, TimeSpan.Zero);
        var result = WeatherDataParser.InterpolateRecord(records[0], timestamp, records, 0);

        Assert.Equal(20, result.TemperatureCelsius);
        Assert.Equal(30, result.CloudCoverPercent);
    }

    [Fact]
    public void InterpolateRecord_HalfHour_InterpolatesMidpoint()
    {
        var records = new[]
        {
            new WeatherRecord { Timestamp = DateTimeOffset.UtcNow, TemperatureCelsius = 20, CloudCoverPercent = 30 },
            new WeatherRecord { Timestamp = DateTimeOffset.UtcNow.AddHours(1), TemperatureCelsius = 26, CloudCoverPercent = 60 },
        };

        var timestamp = new DateTimeOffset(2025, 1, 1, 5, 30, 0, TimeSpan.Zero);
        var result = WeatherDataParser.InterpolateRecord(records[0], timestamp, records, 0);

        Assert.Equal(23, result.TemperatureCelsius, 1); // midpoint of 20–26
        Assert.Equal(45, result.CloudCoverPercent, 0);   // midpoint of 30–60
    }

    [Fact]
    public void InterpolateRecord_LastRecord_ReturnsCurrent()
    {
        var records = new[]
        {
            new WeatherRecord { Timestamp = DateTimeOffset.UtcNow, TemperatureCelsius = 20, CloudCoverPercent = 30 },
        };

        var timestamp = new DateTimeOffset(2025, 1, 1, 5, 30, 0, TimeSpan.Zero);
        var result = WeatherDataParser.InterpolateRecord(records[0], timestamp, records, 0);

        // Can't interpolate to next — returns current
        Assert.Equal(20, result.TemperatureCelsius);
    }

    [Fact]
    public void InterpolateRecord_PreservesRainAndRainfall()
    {
        var records = new[]
        {
            new WeatherRecord { TemperatureCelsius = 20, CloudCoverPercent = 30, IsRaining = true, RainfallMm = 2.5 },
            new WeatherRecord { TemperatureCelsius = 25, CloudCoverPercent = 60, IsRaining = false, RainfallMm = 0 },
        };

        var timestamp = new DateTimeOffset(2025, 1, 1, 5, 30, 0, TimeSpan.Zero);
        var result = WeatherDataParser.InterpolateRecord(records[0], timestamp, records, 0);

        // Rain status comes from current record, not interpolated
        Assert.True(result.IsRaining);
        Assert.Equal(2.5, result.RainfallMm);
    }
}
