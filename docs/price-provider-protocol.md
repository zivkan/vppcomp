# Price Provider Protocol

The simulator communicates with a price provider child process via newline-delimited JSON over stdin/stdout. The price provider supplies import and export energy prices for each simulation interval.

## Message Flow

```
Simulator                          Price Provider
   |                                    |
   |──── init ─────────────────────────>|
   |<─── initAck ──────────────────────|
   |                                    |
   |──── priceRequest ────────────────>|
   |<─── priceResponse ───────────────|
   |                                    |
   |──── priceRequest ────────────────>|
   |<─── priceResponse ───────────────|
   |          ...repeats...             |
```

## Messages

All timestamps in the protocol are UTC.

### `init` (Simulator → Provider)

Sent once at the start. The provider should use this to preload any data it needs for the simulation period.

```json
{
  "type": "init",
  "startDate": "2025-02-28T14:30:00Z",
  "endDate": "2026-02-28T14:30:00Z",
  "timeZoneId": "Australia/Adelaide"
}
```

| Field | Type | Description |
|-------|------|-------------|
| `type` | string | Always `"init"` |
| `startDate` | ISO 8601 DateTimeOffset | Simulation start time (UTC) |
| `endDate` | ISO 8601 DateTimeOffset | Simulation end time (UTC) |
| `timeZoneId` | string | IANA timezone ID for the simulation location |

### `initAck` (Provider → Simulator)

Acknowledge that initialization is complete and the provider is ready to serve price requests.

```json
{
  "type": "initAck"
}
```

### `priceRequest` (Simulator → Provider)

Request current dispatch prices and a pre-dispatch price forecast for a specific timestamp.

```json
{
  "type": "priceRequest",
  "timestamp": "2025-03-15T14:00:00+11:00"
}
```

| Field | Type | Description |
|-------|------|-------------|
| `type` | string | Always `"priceRequest"` |
| `timestamp` | ISO 8601 DateTimeOffset | Time for which prices are needed (on a 5-minute boundary) |

### `priceResponse` (Provider → Simulator)

Return the current dispatch prices and a forecast of future prices (~24 hours ahead).

```json
{
  "type": "priceResponse",
  "dispatch": {
    "importPricePerKwh": 0.0855,
    "exportPricePerKwh": 0.0855
  },
  "preDispatch": [
    {
      "timestamp": "2025-03-15T14:30:00+11:00",
      "importPricePerKwh": 0.09,
      "exportPricePerKwh": 0.09
    },
    {
      "timestamp": "2025-03-15T15:00:00+11:00",
      "importPricePerKwh": 0.12,
      "exportPricePerKwh": 0.12
    }
  ]
}
```

| Field | Type | Description |
|-------|------|-------------|
| `type` | string | Always `"priceResponse"` |
| `dispatch` | object | Current market prices |
| `dispatch.importPricePerKwh` | number | Price to buy from the grid ($/kWh) |
| `dispatch.exportPricePerKwh` | number | Price to sell to the grid ($/kWh) |
| `preDispatch` | array | Forecast prices for upcoming intervals |
| `preDispatch[].timestamp` | ISO 8601 DateTimeOffset | Forecast time |
| `preDispatch[].importPricePerKwh` | number | Predicted import price ($/kWh) |
| `preDispatch[].exportPricePerKwh` | number | Predicted export price ($/kWh) |

## Pricing Notes

- **Wholesale providers** (e.g. AusNEMProvider) set import and export prices to the same value (the NEM Regional Reference Price).
- **Retail/time-of-use providers** can set different import and export prices to model feed-in tariffs vs consumption tariffs.
- The pre-dispatch forecast should cover approximately 24 hours ahead of the requested timestamp.

## Serialization

- JSON uses `camelCase` property names
- Null fields are omitted (`JsonIgnoreCondition.WhenWritingNull`)
- Each message is a single line of JSON (newline-delimited)

## Error Handling

- The provider must respond within 30 seconds or the simulator raises a `TimeoutException`.
- If the provider writes to stderr, the simulator raises a `PriceProviderStderrException` and aborts.
- If the provider exits unexpectedly, the simulator detects the closed stream and aborts.
- The provider should fail loudly (write to stderr and exit) rather than returning incomplete or incorrect data.
