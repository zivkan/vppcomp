using System.Text.Json;
using System.Text.Json.Serialization;

namespace VppSim.HomeProvider;

// === Simulator → Home Provider messages ===

public class HomeInitMessage
{
    [JsonPropertyName("type")]
    public string Type => "init";

    [JsonPropertyName("solarCapacityKw")]
    public double SolarCapacityKw { get; set; }

    [JsonPropertyName("startDate")]
    public DateTimeOffset StartDate { get; set; }

    [JsonPropertyName("endDate")]
    public DateTimeOffset EndDate { get; set; }

    [JsonPropertyName("timeZoneId")]
    public string TimeZoneId { get; set; } = "";
}

public class HomeRequestMessage
{
    [JsonPropertyName("type")]
    public string Type => "homeRequest";

    [JsonPropertyName("timestamp")]
    public DateTimeOffset Timestamp { get; set; }
}

// === Home Provider → Simulator messages ===

public class HomeInitAckMessage
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "initAck";
}

public class HomeResponseMessage
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "homeResponse";

    [JsonPropertyName("consumptionKw")]
    public double ConsumptionKw { get; set; }

    [JsonPropertyName("solarGenerationKw")]
    public double SolarGenerationKw { get; set; }
}

// === Serialization ===

public static class HomeProviderSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Serialize<T>(T message) => JsonSerializer.Serialize(message, Options);
    public static T? Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, Options);
}
