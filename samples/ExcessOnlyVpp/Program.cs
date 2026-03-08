using System.Text.Json;
using ExcessOnlyVpp;

// ExcessOnlyVpp: Exports only excess solar (solar minus consumption) when the battery
// is fully charged and the export price is above zero.

double batteryCapacityKwh = 0;

// Read handshake
var handshakeLine = Console.ReadLine();
if (handshakeLine == null) return;

var handshake = JsonSerializer.Deserialize<JsonElement>(handshakeLine);
if (handshake.GetProperty("type").GetString() != "handshake") return;

batteryCapacityKwh = handshake.GetProperty("batteryCapacityKwh").GetDouble();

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
    double batteryChargeKwh = house.GetProperty("batteryChargeKwh").GetDouble();
    double solarKw = house.GetProperty("solarGenerationKw").GetDouble();
    double consumptionKw = house.GetProperty("consumptionKw").GetDouble();

    var dispatch = msg.GetProperty("dispatch");
    double exportPricePerKwh = dispatch.GetProperty("exportPricePerKwh").GetDouble();

    double gridExchangeKw = ExcessOnlyDecision.Decide(
        solarKw, consumptionKw, batteryChargeKwh, batteryCapacityKwh, exportPricePerKwh);

    Console.WriteLine(JsonSerializer.Serialize(new { type = "decision", gridExchangeKw }));
}
