using System.Text.Json;
using System.Text.Json.Serialization;
using NightExportVpp;

// NightExportVpp: Stores solar during day, exports at inverter limit at night.

double inverterCapacityKw = 5.0;
double reservePercent = 20.0;

// Read handshake
var handshakeLine = Console.ReadLine();
if (handshakeLine == null) return;

var handshake = JsonSerializer.Deserialize<JsonElement>(handshakeLine);
if (handshake.GetProperty("type").GetString() != "handshake") return;

inverterCapacityKw = handshake.GetProperty("inverterCapacityKw").GetDouble();

var reserveLimit = handshake.GetProperty("reserveLimit");
var reserveType = reserveLimit.GetProperty("type").GetString();
var reserveValue = reserveLimit.GetProperty("value").GetDouble();

if (reserveType == "kwh")
{
    double batteryCapacity = handshake.GetProperty("batteryCapacityKwh").GetDouble();
    reservePercent = (reserveValue / batteryCapacity) * 100.0;
}
else
{
    reservePercent = reserveValue;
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

    var house = msg.GetProperty("house");
    double solarGenerationKw = house.GetProperty("solarGenerationKw").GetDouble();
    double batteryPercent = house.GetProperty("batteryChargePercent").GetDouble();

    var dispatch = msg.GetProperty("dispatch");
    double exportPrice = dispatch.GetProperty("exportPricePerKwh").GetDouble();

    double gridExchangeKw = NightExportDecision.Decide(
        solarGenerationKw, batteryPercent, exportPrice, inverterCapacityKw, reservePercent);

    Console.WriteLine(JsonSerializer.Serialize(new { type = "decision", gridExchangeKw }));
}
