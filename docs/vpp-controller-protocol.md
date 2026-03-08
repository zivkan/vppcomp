# VPP Controller Protocol

The simulator communicates with a VPP (Virtual Power Plant) controller child process via newline-delimited JSON over stdin/stdout. The VPP controller decides how much energy to import from or export to the grid at each simulation interval.

## Message Flow

```
Simulator                              VPP Controller
   |                                        |
   |──── handshake ────────────────────────>|
   |<─── handshakeAck ────────────────────|
   |                                        |
   |──── interval ─────────────────────────>|
   |<─── weatherRequest (optional) ────────|
   |──── weatherResponse ──────────────────>|
   |<─── decision ─────────────────────────|
   |                                        |
   |──── interval ─────────────────────────>|
   |<─── decision ─────────────────────────|
   |          ...repeats...                  |
```

After receiving an `interval` message, the VPP may either respond directly with a `decision`, or first request weather data with a `weatherRequest` and then respond with a `decision` after receiving the `weatherResponse`.

## Messages

All timestamps in the protocol are UTC.

### `handshake` (Simulator → VPP)

Sent once at the start to inform the VPP of the system's hardware capabilities and constraints.

```json
{
  "type": "handshake",
  "solarCapacityKw": 6.6,
  "inverterCapacityKw": 5.0,
  "batteryCapacityKwh": 13.5,
  "maxChargeRateKw": 5.0,
  "maxDischargeRateKw": 5.0,
  "reserveLimit": {
    "type": "percent",
    "value": 20
  },
  "startDate": "2025-02-28T14:30:00Z",
  "endDate": "2026-02-28T14:30:00Z",
  "timeZoneId": "Australia/Adelaide"
}
```

| Field | Type | Description |
|-------|------|-------------|
| `type` | string | Always `"handshake"` |
| `solarCapacityKw` | number | Maximum solar panel generation capacity (kW) |
| `inverterCapacityKw` | number | Inverter power limit (kW) |
| `batteryCapacityKwh` | number | Total battery storage capacity (kWh) |
| `maxChargeRateKw` | number | Maximum battery charging rate (kW) |
| `maxDischargeRateKw` | number | Maximum battery discharging rate (kW) |
| `reserveLimit` | object | Minimum battery reserve the VPP must respect |
| `reserveLimit.type` | string | `"percent"` or `"kwh"` |
| `reserveLimit.value` | number | Reserve threshold (0–100 if percent, 0–batteryCapacityKwh if kwh) |
| `startDate` | ISO 8601 DateTimeOffset | Simulation start time (UTC) |
| `endDate` | ISO 8601 DateTimeOffset | Simulation end time (UTC) |
| `timeZoneId` | string | IANA timezone ID for the simulation location |

### `handshakeAck` (VPP → Simulator)

Acknowledge the handshake. The VPP should store the system capabilities for use in decision-making.

```json
{
  "type": "handshakeAck"
}
```

### `interval` (Simulator → VPP)

Sent at each simulation interval (every 5 minutes) with current state, pricing, and forecasts.

```json
{
  "type": "interval",
  "timestamp": "2025-03-15T14:00:00+11:00",
  "intervalMinutes": 5,
  "dispatch": {
    "importPricePerKwh": 0.0855,
    "exportPricePerKwh": 0.0855
  },
  "preDispatch": [
    {
      "timestamp": "2025-03-15T14:30:00+11:00",
      "importPricePerKwh": 0.09,
      "exportPricePerKwh": 0.09
    }
  ],
  "house": {
    "solarGenerationKw": 4.2,
    "batteryChargePercent": 75.0
  }
}
```

| Field | Type | Description |
|-------|------|-------------|
| `type` | string | Always `"interval"` |
| `timestamp` | ISO 8601 DateTimeOffset | Current simulation time |
| `intervalMinutes` | number | Duration of this interval (minutes) |
| `dispatch` | object | Current market prices |
| `dispatch.importPricePerKwh` | number | Current price to buy from grid ($/kWh) |
| `dispatch.exportPricePerKwh` | number | Current price to sell to grid ($/kWh) |
| `preDispatch` | array | Forecast prices for upcoming intervals (~24 hours) |
| `preDispatch[].timestamp` | ISO 8601 DateTimeOffset | Forecast time |
| `preDispatch[].importPricePerKwh` | number | Predicted import price ($/kWh) |
| `preDispatch[].exportPricePerKwh` | number | Predicted export price ($/kWh) |
| `house` | object | Current physical state of the house system |
| `house.solarGenerationKw` | number | Current solar power output (kW) |
| `house.batteryChargePercent` | number | Current battery state of charge (0–100%) |

### `weatherRequest` (VPP → Simulator)

Optional message the VPP can send after receiving an `interval` to request weather data before making a decision.

```json
{
  "type": "weatherRequest"
}
```

### `weatherResponse` (Simulator → VPP)

Sent in response to a `weatherRequest`. Provides current conditions and a 24-hour forecast at hourly intervals.

```json
{
  "type": "weatherResponse",
  "current": {
    "timestamp": "2025-03-15T14:00:00+11:00",
    "temperatureCelsius": 28.5,
    "cloudCoverPercent": 30.0,
    "isRaining": false
  },
  "forecast": [
    {
      "timestamp": "2025-03-15T15:00:00+11:00",
      "temperatureCelsius": 29.0,
      "cloudCoverPercent": 40.0
    },
    {
      "timestamp": "2025-03-15T16:00:00+11:00",
      "temperatureCelsius": 27.5,
      "cloudCoverPercent": 60.0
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
| `forecast` | array | 24-hour forecast at 1-hour intervals (24 entries) |
| `forecast[].timestamp` | ISO 8601 DateTimeOffset | Forecast time |
| `forecast[].temperatureCelsius` | number | Predicted temperature (°C) |
| `forecast[].cloudCoverPercent` | number | Predicted cloud cover (0–100%) |

### `decision` (VPP → Simulator)

The VPP's grid exchange command for this interval. Sent after optionally requesting weather data.

```json
{
  "type": "decision",
  "gridExchangeKw": -3.5
}
```

| Field | Type | Description |
|-------|------|-------------|
| `type` | string | Always `"decision"` |
| `gridExchangeKw` | number | Power flow in kW. **Positive** = import (buy from grid). **Negative** = export (sell to grid). |

## Constraints

- **Reserve limit**: If the VPP requests an export (negative `gridExchangeKw`) when the battery is at or below the reserve limit, the simulator raises a `VppReserveLimitViolationException` and aborts the simulation.
- **Timeout**: The VPP must respond within the configured timeout (default 10 seconds) or the simulator raises a `TimeoutException`.
- **Stderr**: If the VPP writes to stderr, the simulator treats it as an error, raises a `VppStderrException`, and aborts.
- **Rate limits**: The VPP should respect `maxChargeRateKw` and `maxDischargeRateKw` from the handshake.
- **Inverter limit**: The grid exchange is bounded by the inverter capacity.

## Serialization

- JSON uses `camelCase` property names
- Null fields are omitted (`JsonIgnoreCondition.WhenWritingNull`)
- Each message is a single line of JSON (newline-delimited)

## Writing a VPP Controller

See the `samples/` directory for example implementations:

- **MaxExportVpp** — Always exports at inverter capacity while battery is above reserve
- **NightExportVpp** — Exports during nighttime hours
- **ValidatorVpp** — Validates all inputs and returns zero exchange (useful for testing)

A minimal VPP controller reads JSON from stdin line by line, responds to `handshake` with `handshakeAck`, and responds to each `interval` with a `decision`.
