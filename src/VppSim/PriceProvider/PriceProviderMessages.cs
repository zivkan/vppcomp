using System.Text.Json;
using System.Text.Json.Serialization;

namespace VppSim.PriceProvider;

// === Simulator → Price Provider messages ===

public class PriceInitMessage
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

public class PriceRequestMessage
{
    [JsonPropertyName("type")]
    public string Type => "priceRequest";

    [JsonPropertyName("timestamp")]
    public DateTimeOffset Timestamp { get; set; }
}

// === Price Provider → Simulator messages ===

public class PriceInitAckMessage
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "initAck";
}

public class PriceResponseMessage
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "priceResponse";

    [JsonPropertyName("dispatch")]
    public PriceDispatchData Dispatch { get; set; } = new();

    [JsonPropertyName("preDispatch")]
    public List<PreDispatchPriceData> PreDispatch { get; set; } = new();
}

public class PriceDispatchData
{
    [JsonPropertyName("importPricePerKwh")]
    public double ImportPricePerKwh { get; set; }

    [JsonPropertyName("exportPricePerKwh")]
    public double ExportPricePerKwh { get; set; }
}

public class PreDispatchPriceData
{
    [JsonPropertyName("timestamp")]
    public DateTimeOffset Timestamp { get; set; }

    [JsonPropertyName("importPricePerKwh")]
    public double ImportPricePerKwh { get; set; }

    [JsonPropertyName("exportPricePerKwh")]
    public double ExportPricePerKwh { get; set; }
}

// === Serialization ===

public static class PriceProviderSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Serialize<T>(T message) => JsonSerializer.Serialize(message, Options);
    public static T? Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, Options);
}