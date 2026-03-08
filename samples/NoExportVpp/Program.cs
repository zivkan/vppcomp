using System.Text.Json;

// NoExportVpp: Never exports to grid. Always returns gridExchangeKw = 0.
// The battery charges from solar excess and discharges to cover house demand.
// Grid import only happens when battery is depleted to reserve level.

// Read handshake
var handshakeLine = Console.ReadLine();
if (handshakeLine == null) return;

var handshake = JsonSerializer.Deserialize<JsonElement>(handshakeLine);
if (handshake.GetProperty("type").GetString() != "handshake") return;

// Send handshake ack
Console.WriteLine(JsonSerializer.Serialize(new { type = "handshakeAck" }));

// Process intervals — always respond with zero grid exchange
string? line;
while ((line = Console.ReadLine()) != null)
{
    var msg = JsonSerializer.Deserialize<JsonElement>(line);
    var type = msg.GetProperty("type").GetString();
    if (type != "interval") continue;

    Console.WriteLine(JsonSerializer.Serialize(new { type = "decision", gridExchangeKw = 0.0 }));
}
