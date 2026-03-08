// SampleHomeProvider: Simulates a house with solar panels.
// Estimates consumption from a typical residential profile and solar generation
// from a clear-sky model adjusted for weather. Requests weather from the simulator.
//
// CLI args: --latitude <lat> --longitude <lon>
// Latitude is used for solar angle calculations.

using System.Text.Json;
using SampleHomeProvider;

var jsonOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

// Parse CLI args
double latitude = -33.87;
double longitude = 151.21;

for (int i = 0; i < args.Length; i++)
{
    switch (args[i].ToLowerInvariant())
    {
        case "--latitude": latitude = double.Parse(args[++i]); break;
        case "--longitude": longitude = double.Parse(args[++i]); break;
    }
}

// Read init message
var initLine = Console.ReadLine();
if (initLine == null) return;

var init = JsonSerializer.Deserialize<JsonElement>(initLine);
if (init.GetProperty("type").GetString() != "init")
{
    Console.Error.WriteLine($"Expected init message, got: {init.GetProperty("type").GetString()}");
    return;
}

double solarCapacityKw = init.GetProperty("solarCapacityKw").GetDouble();
string timeZoneId = init.GetProperty("timeZoneId").GetString()
    ?? throw new InvalidOperationException("Missing timeZoneId in init message");
var tz = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);

// Send init ack
Console.WriteLine(JsonSerializer.Serialize(new { type = "initAck" }));

// Process home requests
string? line;
while ((line = Console.ReadLine()) != null)
{
    var msg = JsonSerializer.Deserialize<JsonElement>(line);
    var type = msg.GetProperty("type").GetString();
    if (type != "homeRequest") continue;

    var timestampUtc = DateTimeOffset.Parse(msg.GetProperty("timestamp").GetString()!);

    // Request weather from simulator
    Console.WriteLine(JsonSerializer.Serialize(new { type = "weatherRequest" }));

    var weatherLine = Console.ReadLine()
        ?? throw new InvalidOperationException("Simulator closed connection");
    var weather = JsonSerializer.Deserialize<JsonElement>(weatherLine);

    double temperature = weather.GetProperty("current").GetProperty("temperatureCelsius").GetDouble();
    double cloudCover = weather.GetProperty("current").GetProperty("cloudCoverPercent").GetDouble();
    bool isRaining = weather.GetProperty("current").GetProperty("isRaining").GetBoolean();

    // Convert UTC to local time for time-of-day calculations
    var localTime = TimeZoneInfo.ConvertTime(timestampUtc, tz);

    double consumptionKw = ConsumptionModel.GetConsumption(localTime, temperature);
    double solarGenerationKw = SolarModel.GetSolarGeneration(localTime, solarCapacityKw, latitude, cloudCover, isRaining);

    var response = new
    {
        type = "homeResponse",
        consumptionKw,
        solarGenerationKw,
    };

    Console.WriteLine(JsonSerializer.Serialize(response, jsonOptions));
}
