# Home Provider Protocol

The Home Provider is a child process that reports household energy consumption and solar generation for each simulation interval. The simulator communicates with it via newline-delimited JSON over stdin/stdout.

All timestamps in the protocol are UTC.

## Protocol Flow

```
Simulator                          Home Provider
    |                                    |
    |--- init -------------------------→|
    |←-- initAck ---------------------- |
    |                                    |
    |--- homeRequest -----------------→ |
    |←-- weatherRequest (optional) ---- |
    |--- weatherResponse -------------→ |
    |←-- homeResponse ---------------- |
    |                                    |
    |--- homeRequest -----------------→ |
    |←-- homeResponse ---------------- |
    |    (repeat for each interval)      |
    |                                    |
    |    (stdin closed = shutdown)        |
```

## Messages

### Phase 1: Initialization

#### Simulator → Home Provider: `init`

Sent once at startup to configure the home provider.

| Field | Type | Description |
|-------|------|-------------|
| `type` | string | `"init"` |
| `solarCapacityKw` | number | Solar panel capacity in kilowatts (e.g. 6.6) |
| `startDate` | string | ISO 8601 UTC timestamp — simulation start |
| `endDate` | string | ISO 8601 UTC timestamp — simulation end |
| `timeZoneId` | string | IANA timezone ID for the simulation location (e.g. `"Australia/Adelaide"`) |

```json
{ "type": "init", "solarCapacityKw": 6.6, "startDate": "2025-02-28T14:30:00Z", "endDate": "2026-02-28T14:30:00Z", "timeZoneId": "Australia/Adelaide" }
```

#### Home Provider → Simulator: `initAck`

Acknowledges successful initialization.

| Field | Type | Description |
|-------|------|-------------|
| `type` | string | `"initAck"` |

```json
{ "type": "initAck" }
```

### Phase 2: Simulation Loop

#### Simulator → Home Provider: `homeRequest`

Sent for each 5-minute simulation interval.

| Field | Type | Description |
|-------|------|-------------|
| `type` | string | `"homeRequest"` |
| `timestamp` | string | ISO 8601 UTC timestamp (e.g. `"2025-03-15T03:00:00Z"`) |

```json
{ "type": "homeRequest", "timestamp": "2025-03-15T03:00:00Z" }
```

#### Home Provider → Simulator: `weatherRequest` (optional)

The home provider may request weather data before responding. This allows the provider to adjust consumption (HVAC) and solar generation based on temperature and cloud cover.

| Field | Type | Description |
|-------|------|-------------|
| `type` | string | `"weatherRequest"` |

```json
{ "type": "weatherRequest" }
```

#### Simulator → Home Provider: `weatherResponse`

Sent only if the home provider requested weather. Contains current conditions and a 24-hour forecast.

| Field | Type | Description |
|-------|------|-------------|
| `type` | string | `"weatherResponse"` |
| `current` | object | Current weather conditions |
| `current.timestamp` | string | ISO 8601 UTC timestamp |
| `current.temperatureCelsius` | number | Temperature in °C |
| `current.cloudCoverPercent` | number | Cloud cover percentage (0–100) |
| `current.isRaining` | boolean | Whether it is currently raining |
| `current.rainfallMm` | number | Rainfall in mm |
| `forecast` | array | Hourly forecast for next 24 hours |
| `forecast[].timestamp` | string | ISO 8601 UTC timestamp |
| `forecast[].temperatureCelsius` | number | Forecast temperature |
| `forecast[].cloudCoverPercent` | number | Forecast cloud cover |
| `forecast[].isRaining` | boolean | Whether rain is forecast |
| `forecast[].rainfallMm` | number | Forecast rainfall in mm |

```json
{
  "type": "weatherResponse",
  "current": {
    "timestamp": "2025-03-15T03:00:00Z",
    "temperatureCelsius": 28.5,
    "cloudCoverPercent": 30.0,
    "isRaining": false,
    "rainfallMm": 0.0
  },
  "forecast": [
    {
      "timestamp": "2025-03-15T04:00:00Z",
      "temperatureCelsius": 27.0,
      "cloudCoverPercent": 35.0,
      "isRaining": false,
      "rainfallMm": 0.0
    }
  ]
}
```

#### Home Provider → Simulator: `homeResponse`

The home provider's response with consumption and generation data.

| Field | Type | Description |
|-------|------|-------------|
| `type` | string | `"homeResponse"` |
| `consumptionKw` | number | House power consumption in kW |
| `solarGenerationKw` | number | Solar power generation in kW |

```json
{ "type": "homeResponse", "consumptionKw": 1.8, "solarGenerationKw": 4.2 }
```

## Error Handling

- The home provider writes errors to stderr. Any stderr output causes the simulator to abort.
- If the home provider does not respond within the configured timeout, the simulator aborts.
- The simulator closes stdin when the simulation ends; the home provider should exit cleanly.

## CLI Arguments

Home providers receive configuration via CLI arguments (specified in the config file's `home.args`). The SampleHomeProvider expects:

| Argument | Description |
|----------|-------------|
| `--latitude` | Location latitude (e.g. `-34.93`) |
| `--longitude` | Location longitude (e.g. `138.60`) |
