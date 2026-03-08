using System.Text.Json;
using System.Text.Json.Serialization;

namespace VppSim.WeatherProvider;

// === Simulator → Weather Provider messages ===

public class WeatherInitMessage
{
    [JsonPropertyName("type")]
    public string Type => "init";

    [JsonPropertyName("startDate")]
    public DateTimeOffset StartDate { get; set; }

    [JsonPropertyName("endDate")]
    public DateTimeOffset EndDate { get; set; }

    [JsonPropertyName("timeZoneId")]
    public string TimeZoneId { get; set; } = "";
}

public class WeatherProviderRequestMessage
{
    [JsonPropertyName("type")]
    public string Type => "weatherRequest";

    [JsonPropertyName("timestamp")]
    public DateTimeOffset Timestamp { get; set; }
}

// === Weather Provider → Simulator messages ===

public class WeatherInitAckMessage
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "initAck";
}

public class WeatherProviderResponseMessage
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "weatherResponse";

    [JsonPropertyName("current")]
    public WeatherPointData Current { get; set; } = new();

    [JsonPropertyName("forecast")]
    public List<WeatherPointData> Forecast { get; set; } = new();
}

public class WeatherPointData
{
    [JsonPropertyName("timestamp")]
    public DateTimeOffset Timestamp { get; set; }

    [JsonPropertyName("temperatureCelsius")]
    public double TemperatureCelsius { get; set; }

    [JsonPropertyName("cloudCoverPercent")]
    public double CloudCoverPercent { get; set; }

    [JsonPropertyName("isRaining")]
    public bool IsRaining { get; set; }

    [JsonPropertyName("rainfallMm")]
    public double RainfallMm { get; set; }
}

// === Serialization ===

public static class WeatherProviderSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Serialize<T>(T message) => JsonSerializer.Serialize(message, Options);
    public static T? Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, Options);
}
