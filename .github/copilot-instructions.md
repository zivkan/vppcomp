# Copilot Instructions

## Project Overview

VppSim is a .NET 10.0 VPP (Virtual Power Plant) energy trading simulator for Australia's National Electricity Market (NEM). It simulates a residential house with solar panels and a battery, running a 12-month trading simulation and reporting profit/loss.

## Architecture

Multi-process architecture with VppSim as the central orchestrator, communicating with four child processes via newline-delimited JSON over stdin/stdout:

1. **VppSim** (`src/VppSim/`) — Main simulator. Orchestrates battery state, trading, and all child processes.
2. **Price Provider** (e.g. `src/AusNEMProvider/`, `samples/SampleRetailerProvider/`) — Supplies import/export energy prices. Started via config `pricing.path`.
3. **Weather Provider** (e.g. `src/OpenMeteoProvider/`) — Supplies current weather and forecasts. Started via config `weather.path`.
4. **Home Provider** (e.g. `src/SampleHomeProvider/`) — Reports house consumption and solar generation. Started via config `home.path`.
5. **VPP Controller** (e.g. `samples/MaxExportVpp/`) — Makes grid exchange decisions (buy/sell energy). Started via config `vpp.path`.

### Key Namespaces

- `VppSim.Configuration` — `SimulationConfig`, `ConfigFile` with battery, solar, inverter, location defaults
- `VppSim.WeatherProvider` — Weather provider protocol messages and process manager
- `VppSim.HomeProvider` — Home provider protocol messages and process manager
- `VppSim.Models` — `BatteryModel`, `TradingLedger`
- `VppSim.PriceProvider` — Price provider protocol messages and process manager
- `VppSim.Simulation` — `SimulationEngine` main loop
- `VppSim.Vpp` — VPP protocol messages and process manager

## JSON Protocols

All child processes communicate via newline-delimited JSON over stdin/stdout. All timestamps are UTC. Full protocol documentation:

- [Price Provider Protocol](../docs/price-provider-protocol.md)
- [Weather Provider Protocol](../docs/weather-provider-protocol.md)
- [Home Provider Protocol](../docs/home-provider-protocol.md)
- [VPP Controller Protocol](../docs/vpp-controller-protocol.md)

## Building and Running

```sh
# Build everything
dotnet build VppSim.slnx

# Run tests
dotnet test VppSim.slnx

# Run simulation (from src/VppSim/)
dotnet run -- run vppsim.json

# Query prices (from src/VppSim/)
dotnet run -- query price --config vppsim.json --timestamp 2025-01-15T14:00:00+11:00

# Query weather
dotnet run -- query weather --config vppsim.json --timestamp 2025-01-15T14:00:00+11:00
```

## Development Conventions

- Target `net10.0` for all projects
- Nullable reference types enabled (`<Nullable>enable</Nullable>`)
- Implicit usings enabled
- No external NuGet dependencies in the core simulator
- Use `System.Text.Json` with `JsonPropertyName` attributes and camelCase property names
- JSON serialization uses `JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }`
- Errors go to stderr, protocol messages go to stdout
- **Fail early on all errors** — never silently ignore, catch-and-swallow, or suppress exceptions. Let errors propagate and crash the app. Only ignore or suppress errors when explicitly told to
- Child processes must also fail loudly — never silently return incomplete or fallback data
- **Aggressively cache HTTP responses** — cache the raw response body (not parsed data) so parser bugs don't require re-downloading. Cache 404s and other error responses too, to avoid repeating known-bad requests

## AEMO NEM Data

- Archive URL: `https://www.nemweb.com.au/Data_Archive/Wholesale_Electricity/MMSDM/{year}/MMSDM_{year}_{month:00}/MMSDM_Historical_Data_SQLLoader/DATA/`
- Old format (≤ Jul 2024): `PUBLIC_DVD_{TABLE}_{yyyyMM}010000.zip`
- New format (≥ Aug 2024): `PUBLIC_ARCHIVE#{TABLE}#FILE01#{yyyyMM}010000.zip` (# URL-encoded as %23)
- Large tables split into FILE01, FILE02, ... — download all until 404
- Pre-dispatch table name changed: `PREDISPATCHPRICE_D` (old) → `PREDISPATCHPRICE` (new)
- AEMO timestamps are AEST (UTC+10)
- CSV format: I rows = headers, D rows = data, C rows = metadata
- Publication delay: ~4–6 weeks after month end; 404 for recent months is expected

## Testing

XUnit tests in `tests/VppSim.Tests/`. Test classes covering the core models:

- `BatteryModelTests` — charge/discharge, capacity limits, efficiency
- `TradingLedgerTests` — import/export P&L, training vs competition periods

## Key Design Decisions

- Import and export prices are separate — wholesale providers set them equal, but time-of-use tariffs can differ
- Default simulation period: last 12 months (first of month 12 months ago → first of current month)
- First month is a training period (not counted in competition P&L)
- Battery reserve limit is a hard constraint — VPP violations abort the simulation
- Pre-dispatch forecast covers ~24 hours ahead
- Weather data includes current conditions and 24-hour forecast
