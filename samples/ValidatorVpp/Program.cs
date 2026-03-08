using System.Text.Json;

// ValidatorVpp: Validates simulator inputs every interval.
// Always returns zero import/export. Writes to stderr and exits on validation failure.

// Read handshake
var handshakeLine = Console.ReadLine();
if (handshakeLine == null) return;

var handshake = JsonSerializer.Deserialize<JsonElement>(handshakeLine);
if (handshake.GetProperty("type").GetString() != "handshake")
{
    Console.Error.WriteLine("Expected handshake message");
    return;
}

// Send handshake ack
Console.WriteLine(JsonSerializer.Serialize(new { type = "handshakeAck" }));

// Process intervals
string? line;
while ((line = Console.ReadLine()) != null)
{
    var msg = JsonSerializer.Deserialize<JsonElement>(line);
    var type = msg.GetProperty("type").GetString();
    if (type != "interval") continue;

    var timestamp = msg.GetProperty("timestamp").GetString();

    // Validate dispatch prices exist
    var dispatch = msg.GetProperty("dispatch");
    if (!dispatch.TryGetProperty("importPricePerKwh", out _))
    {
        Console.Error.WriteLine($"[{timestamp}] Missing dispatch importPricePerKwh");
        return;
    }
    if (!dispatch.TryGetProperty("exportPricePerKwh", out _))
    {
        Console.Error.WriteLine($"[{timestamp}] Missing dispatch exportPricePerKwh");
        return;
    }

    // Validate pre-dispatch has at least 20 hours of forecasts (40 half-hourly periods)
    var preDispatch = msg.GetProperty("preDispatch");
    int preDispatchCount = preDispatch.GetArrayLength();
    if (preDispatchCount < 40)
    {
        Console.Error.WriteLine($"[{timestamp}] Expected at least 40 pre-dispatch periods (20 hours), got {preDispatchCount}");
        return;
    }

    // Request weather
    Console.WriteLine(JsonSerializer.Serialize(new { type = "weatherRequest" }));

    var weatherLine = Console.ReadLine();
    if (weatherLine == null)
    {
        Console.Error.WriteLine($"[{timestamp}] No weather response received");
        return;
    }

    var weather = JsonSerializer.Deserialize<JsonElement>(weatherLine);
    if (weather.GetProperty("type").GetString() != "weatherResponse")
    {
        Console.Error.WriteLine($"[{timestamp}] Expected weatherResponse, got: {weather.GetProperty("type").GetString()}");
        return;
    }

    // Validate current weather exists
    if (!weather.TryGetProperty("current", out var current))
    {
        Console.Error.WriteLine($"[{timestamp}] Missing current weather data");
        return;
    }

    if (!current.TryGetProperty("temperatureCelsius", out _))
    {
        Console.Error.WriteLine($"[{timestamp}] Missing current temperature");
        return;
    }

    // Validate at least 20 hours of weather forecast
    var forecast = weather.GetProperty("forecast");
    int forecastCount = forecast.GetArrayLength();
    if (forecastCount < 20)
    {
        Console.Error.WriteLine($"[{timestamp}] Expected at least 20 weather forecast hours, got {forecastCount}");
        return;
    }

    // All validations passed — return zero exchange
    Console.WriteLine(JsonSerializer.Serialize(new { type = "decision", gridExchangeKw = 0.0 }));
}