using System.Globalization;
using System.Text.Json;

namespace OpenMeteoProvider;

public class WeatherRecord
{
    public DateTimeOffset Timestamp { get; set; }
    public double TemperatureCelsius { get; set; }
    public double CloudCoverPercent { get; set; }
    public bool IsRaining { get; set; }
    public double RainfallMm { get; set; }
}

public static class WeatherDataParser
{
    public static WeatherRecord[] ParseOpenMeteoResponse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (!root.TryGetProperty("hourly", out var hourly))
            return Array.Empty<WeatherRecord>();

        var times = hourly.GetProperty("time");
        var temps = hourly.GetProperty("temperature_2m");
        var clouds = hourly.GetProperty("cloud_cover");
        var rains = hourly.GetProperty("rain");

        int count = times.GetArrayLength();
        var records = new WeatherRecord[count];

        for (int i = 0; i < count; i++)
        {
            string timeStr = times[i].GetString()!;
            var ts = DateTimeOffset.Parse(timeStr, CultureInfo.InvariantCulture);

            double temp = temps[i].ValueKind == JsonValueKind.Null ? 20 : temps[i].GetDouble();
            double cloud = clouds[i].ValueKind == JsonValueKind.Null ? 50 : clouds[i].GetDouble();
            double rain = rains[i].ValueKind == JsonValueKind.Null ? 0 : rains[i].GetDouble();

            records[i] = new WeatherRecord
            {
                Timestamp = ts,
                TemperatureCelsius = Math.Round(temp, 1),
                CloudCoverPercent = Math.Clamp(Math.Round(cloud, 0), 0, 100),
                IsRaining = rain > 0.1,
                RainfallMm = Math.Round(rain, 1),
            };
        }

        return records;
    }

    public static WeatherRecord InterpolateRecord(
        WeatherRecord current, DateTimeOffset timestamp,
        WeatherRecord[] records, int hourIndex)
    {
        double minuteFraction = timestamp.Minute / 60.0;
        if (minuteFraction < 0.01 || hourIndex + 1 >= records.Length)
        {
            return new WeatherRecord
            {
                Timestamp = timestamp,
                TemperatureCelsius = current.TemperatureCelsius,
                CloudCoverPercent = current.CloudCoverPercent,
                IsRaining = current.IsRaining,
                RainfallMm = current.RainfallMm,
            };
        }

        var next = records[hourIndex + 1];
        return new WeatherRecord
        {
            Timestamp = timestamp,
            TemperatureCelsius = Math.Round(
                current.TemperatureCelsius + (next.TemperatureCelsius - current.TemperatureCelsius) * minuteFraction, 1),
            CloudCoverPercent = Math.Round(
                current.CloudCoverPercent + (next.CloudCoverPercent - current.CloudCoverPercent) * minuteFraction, 0),
            IsRaining = current.IsRaining,
            RainfallMm = current.RainfallMm,
        };
    }

    public static int GetHourIndex(DateTimeOffset timestamp)
    {
        var monthStart = new DateTimeOffset(timestamp.Year, timestamp.Month, 1, 0, 0, 0, timestamp.Offset);
        return (int)(timestamp - monthStart).TotalHours;
    }
}
