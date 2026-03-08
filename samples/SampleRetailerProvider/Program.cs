// SampleRetailerProvider: A time-of-use retail electricity price provider.
// Import prices vary by time of day; export is a flat feed-in tariff.
//
// Tariff schedule (local time):
//   10:00–15:00  → $0.35/kWh "shoulder"
//   01:00–06:00  → $0.25/kWh "off-peak"
//   Other times  → $0.55/kWh "peak"
// Export:  $0.02/kWh all times

using System.Text.Json;
using SampleRetailerProvider;

var jsonOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

// Read init message
var initLine = Console.ReadLine();
if (initLine == null) return;

var init = JsonSerializer.Deserialize<JsonElement>(initLine);
if (init.GetProperty("type").GetString() != "init")
{
    Console.Error.WriteLine($"Expected init message, got: {init.GetProperty("type").GetString()}");
    return;
}

var timeZoneId = init.GetProperty("timeZoneId").GetString()!;
var timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);

// No data to preload — prices are purely time-based
Console.WriteLine(JsonSerializer.Serialize(new { type = "initAck" }));

const double ExportPricePerKwh = TimeOfUsePricing.ExportPricePerKwh;

// Process price requests
string? line;
while ((line = Console.ReadLine()) != null)
{
    var msg = JsonSerializer.Deserialize<JsonElement>(line);
    var type = msg.GetProperty("type").GetString();

    if (type != "priceRequest") continue;

    var timestamp = DateTimeOffset.Parse(msg.GetProperty("timestamp").GetString()!);

    // Build 24-hour pre-dispatch forecast at 30-minute intervals
    var preDispatch = new List<object>();
    for (int i = 1; i <= 48; i++)
    {
        var forecastTime = timestamp.AddMinutes(i * 30);
        preDispatch.Add(new
        {
            timestamp = forecastTime,
            importPricePerKwh = TimeOfUsePricing.GetImportPrice(forecastTime, timeZone),
            exportPricePerKwh = ExportPricePerKwh,
        });
    }

    var response = new
    {
        type = "priceResponse",
        dispatch = new
        {
            importPricePerKwh = TimeOfUsePricing.GetImportPrice(timestamp, timeZone),
            exportPricePerKwh = ExportPricePerKwh,
        },
        preDispatch,
    };

    Console.WriteLine(JsonSerializer.Serialize(response, jsonOptions));
}
