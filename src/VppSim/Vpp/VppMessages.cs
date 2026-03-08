using System.Text.Json;
using System.Text.Json.Serialization;

namespace VppSim.Vpp;

// Base message with type discriminator
public abstract class VppMessage
{
    [JsonPropertyName("type")]
    public abstract string Type { get; }
}

// === Simulator → VPP messages ===

public class HandshakeMessage : VppMessage
{
    [JsonPropertyName("type")]
    public override string Type => "handshake";

    [JsonPropertyName("solarCapacityKw")]
    public double SolarCapacityKw { get; set; }

    [JsonPropertyName("inverterCapacityKw")]
    public double InverterCapacityKw { get; set; }

    [JsonPropertyName("batteryCapacityKwh")]
    public double BatteryCapacityKwh { get; set; }

    [JsonPropertyName("maxChargeRateKw")]
    public double MaxChargeRateKw { get; set; }

    [JsonPropertyName("maxDischargeRateKw")]
    public double MaxDischargeRateKw { get; set; }

    [JsonPropertyName("reserveLimit")]
    public ReserveLimitDto ReserveLimit { get; set; } = new();

    [JsonPropertyName("startDate")]
    public DateTimeOffset StartDate { get; set; }

    [JsonPropertyName("endDate")]
    public DateTimeOffset EndDate { get; set; }

    [JsonPropertyName("timeZoneId")]
    public string TimeZoneId { get; set; } = "";
}

public class ReserveLimitDto
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "percent"; // "percent" or "kwh"

    [JsonPropertyName("value")]
    public double Value { get; set; }
}

public class IntervalMessage : VppMessage
{
    [JsonPropertyName("type")]
    public override string Type => "interval";

    [JsonPropertyName("timestamp")]
    public DateTimeOffset Timestamp { get; set; }

    [JsonPropertyName("intervalMinutes")]
    public int IntervalMinutes { get; set; }

    [JsonPropertyName("dispatch")]
    public DispatchData Dispatch { get; set; } = new();

    [JsonPropertyName("preDispatch")]
    public List<PreDispatchData> PreDispatch { get; set; } = new();

    [JsonPropertyName("house")]
    public HouseState House { get; set; } = new();
}

public class DispatchData
{
    [JsonPropertyName("importPricePerKwh")]
    public double ImportPricePerKwh { get; set; }

    [JsonPropertyName("exportPricePerKwh")]
    public double ExportPricePerKwh { get; set; }
}

public class PreDispatchData
{
    [JsonPropertyName("timestamp")]
    public DateTimeOffset Timestamp { get; set; }

    [JsonPropertyName("importPricePerKwh")]
    public double ImportPricePerKwh { get; set; }

    [JsonPropertyName("exportPricePerKwh")]
    public double ExportPricePerKwh { get; set; }
}

public class HouseState
{
    [JsonPropertyName("solarGenerationKw")]
    public double SolarGenerationKw { get; set; }

    [JsonPropertyName("consumptionKw")]
    public double ConsumptionKw { get; set; }

    [JsonPropertyName("batteryChargePercent")]
    public double BatteryChargePercent { get; set; }

    [JsonPropertyName("batteryChargeKwh")]
    public double BatteryChargeKwh { get; set; }
}

// Weather response (sent by simulator when VPP requests weather)
public class WeatherResponseMessage : VppMessage
{
    [JsonPropertyName("type")]
    public override string Type => "weatherResponse";

    [JsonPropertyName("current")]
    public WeatherData Current { get; set; } = new();

    [JsonPropertyName("forecast")]
    public List<WeatherForecastData> Forecast { get; set; } = new();
}

public class WeatherData
{
    [JsonPropertyName("timestamp")]
    public DateTimeOffset Timestamp { get; set; }

    [JsonPropertyName("temperatureCelsius")]
    public double TemperatureCelsius { get; set; }

    [JsonPropertyName("cloudCoverPercent")]
    public double CloudCoverPercent { get; set; }

    [JsonPropertyName("isRaining")]
    public bool IsRaining { get; set; }
}

public class WeatherForecastData
{
    [JsonPropertyName("timestamp")]
    public DateTimeOffset Timestamp { get; set; }

    [JsonPropertyName("temperatureCelsius")]
    public double TemperatureCelsius { get; set; }

    [JsonPropertyName("cloudCoverPercent")]
    public double CloudCoverPercent { get; set; }
}

// === VPP → Simulator messages ===

public class HandshakeAckMessage
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "handshakeAck";
}

// VPP requests weather data from the simulator
public class WeatherRequestMessage
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "weatherRequest";
}

public class DecisionMessage
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "decision";

    [JsonPropertyName("gridExchangeKw")]
    public double GridExchangeKw { get; set; } // negative = export, positive = import
}

// Generic message for reading the "type" field to determine message kind
public class TypedMessage
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "";
}

// === Serialization helpers ===

public static class VppSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static string Serialize<T>(T message) => JsonSerializer.Serialize(message, Options);

    public static T? Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, Options);
}
