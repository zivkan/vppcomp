# Weather Provider Protocol

The simulator communicates with a weather provider child process via newline-delimited JSON over stdin/stdout. The weather provider supplies current conditions and a forecast for each simulation interval.

## Message Flow

```
Simulator                          Weather Provider
   |                                      |
   |──── init ───────────────────────────>|
   |<─── initAck ────────────────────────|
   |                                      |
   |──── weatherRequest ─────────────────>|
   |<─── weatherResponse ────────────────|
   |                                      |
   |──── weatherRequest ─────────────────>|
   |<─── weatherResponse ────────────────|
   |          ...repeats...               |
```

## Messages

All timestamps in the protocol are UTC.

### `init` (Simulator → Provider)

Sent once at the start. The provider should use this to preload data for the simulation period.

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

Location-specific parameters (latitude, longitude) are passed as command-line arguments to the provider executable, not in the init message.

### `initAck` (Provider → Simulator)

Acknowledge that initialization is complete and the provider is ready to serve requests.

```json
{
  "type": "initAck"
}
```

### `weatherRequest` (Simulator → Provider)

Request current weather conditions and a 24-hour forecast for a specific timestamp.

```json
{
  "type": "weatherRequest",
  "timestamp": "2025-03-15T14:00:00+11:00"
}
```

| Field | Type | Description |
|-------|------|-------------|
| `type` | string | Always `"weatherRequest"` |
| `timestamp` | ISO 8601 DateTimeOffset | Time for which weather is needed |

### `weatherResponse` (Provider → Simulator)

Return current conditions and a 24-hour hourly forecast.

```json
{
  "type": "weatherResponse",
  "current": {
    "timestamp": "2025-03-15T14:00:00+11:00",
    "temperatureCelsius": 28.5,
    "cloudCoverPercent": 30.0,
    "isRaining": false,
    "rainfallMm": 0.0
  },
  "forecast": [
    {
      "timestamp": "2025-03-15T15:00:00+11:00",
      "temperatureCelsius": 29.0,
      "cloudCoverPercent": 40.0,
      "isRaining": false,
      "rainfallMm": 0.0
    }
  ]
}
```

| Field | Type | Description |
|-------|------|-------------|
| `type` | string | Always `"weatherResponse"` |
| `current` | object | Current weather conditions |
| `current.timestamp` | ISO 8601 DateTimeOffset | Current time |
| `current.temperatureCelsius` | number | Air temperature (°C) |
| `current.cloudCoverPercent` | number | Cloud cover (0–100%) |
| `current.isRaining` | boolean | Whether precipitation is occurring |
| `current.rainfallMm` | number | Rainfall amount (mm) |
| `forecast` | array | 24-hour forecast at hourly intervals (24 entries) |
| `forecast[].timestamp` | ISO 8601 DateTimeOffset | Forecast time |
| `forecast[].temperatureCelsius` | number | Predicted temperature (°C) |
| `forecast[].cloudCoverPercent` | number | Predicted cloud cover (0–100%) |
| `forecast[].isRaining` | boolean | Whether precipitation is predicted |
| `forecast[].rainfallMm` | number | Predicted rainfall (mm) |

## Serialization

- JSON uses `camelCase` property names
- Null fields are omitted (`JsonIgnoreCondition.WhenWritingNull`)
- Each message is a single line of JSON (newline-delimited)

## Error Handling

- The provider must respond within 30 seconds or the simulator raises a `TimeoutException`.
- If the provider writes to stderr, the simulator raises a `WeatherProviderStderrException` and aborts.
- If the provider exits unexpectedly, the simulator detects the closed stream and aborts.
- The provider should fail loudly (write to stderr and exit) rather than returning incomplete data.
