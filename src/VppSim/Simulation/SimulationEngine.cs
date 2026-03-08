using VppSim.Configuration;
using VppSim.HomeProvider;
using VppSim.Models;
using VppSim.PriceProvider;
using VppSim.Vpp;
using VppSim.WeatherProvider;

namespace VppSim.Simulation;

public class IntervalSnapshot
{
    public DateTimeOffset Timestamp { get; set; }
    public double SolarKw { get; set; }
    public double ConsumptionKw { get; set; }
    public double SolarKwh { get; set; }
    public double ConsumptionKwh { get; set; }
    public double BatteryPercent { get; set; }
    public double BatteryFlowKwh { get; set; } // positive = discharge, negative = charge
    public double ImportPricePerKwh { get; set; }
    public double ExportPricePerKwh { get; set; }
    public double GridExchangeKwh { get; set; } // positive = import, negative = export (includes unmet demand + VPP)
    public double IntervalCost { get; set; }
    public double TemperatureCelsius { get; set; }
}

public class SimulationResult
{
    public double CompetitionProfitLoss { get; set; }
    public double TrainingProfitLoss { get; set; }
    public double TotalProfitLoss { get; set; }
    public double TotalImportKwh { get; set; }
    public double TotalExportKwh { get; set; }
    public List<Models.MonthlyReport> MonthlyBreakdown { get; set; } = new();
    public List<IntervalSnapshot> Intervals { get; set; } = new();
    public bool Aborted { get; set; }
    public string? AbortReason { get; set; }
}

public class SimulationEngine
{
    private readonly SimulationConfig _config;

    public SimulationEngine(SimulationConfig config)
    {
        _config = config;
    }

    public async Task<SimulationResult> RunAsync(CancellationToken ct = default)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(_config.TimeZoneId!);
        var startLocal = _config.SimulationStartDate.Value;
        var endLocal = _config.SimulationEndDate.Value;
        var startOffset = new DateTimeOffset(startLocal, tz.GetUtcOffset(startLocal));
        var endOffset = new DateTimeOffset(endLocal, tz.GetUtcOffset(endLocal));
        var startUtc = startOffset.ToUniversalTime();
        var endUtc = endOffset.ToUniversalTime();

        // Initialize components
        var battery = new BatteryModel(
            _config.BatteryCapacityKwh.Value,
            _config.MaxChargeRateKw.Value,
            _config.MaxDischargeRateKw.Value,
            _config.MinStateOfChargePercent.Value,
            _config.BatteryEfficiency.Value,
            _config.InverterCapacityKw.Value,
            _config.InitialChargePercent.Value);
        var ledger = new TradingLedger(startOffset, _config.TrainingMonths.Value);

        // Start weather provider
        Console.WriteLine("Starting weather provider...");
        await using var weatherProvider = new WeatherProviderProcessManager(
            _config.WeatherProviderExecutablePath!,
            _config.WeatherProviderArguments ?? "",
            _config.WeatherProviderTimeoutSeconds ?? 30);

        try
        {
            await weatherProvider.StartAndInitAsync(startUtc, endUtc, _config.TimeZoneId!, ct);
        }
        catch (Exception ex)
        {
            return new SimulationResult
            {
                Aborted = true,
                AbortReason = $"Weather provider init failed: {ex.Message}"
            };
        }

        // Start home provider
        Console.WriteLine("Starting home provider...");
        await using var homeProvider = new HomeProviderProcessManager(
            _config.HomeProviderExecutablePath!,
            _config.HomeProviderArguments ?? "",
            _config.HomeProviderTimeoutSeconds ?? 30);

        try
        {
            await homeProvider.StartAndInitAsync(_config.SolarCapacityKw.Value, startUtc, endUtc, _config.TimeZoneId!, ct);
        }
        catch (Exception ex)
        {
            return new SimulationResult
            {
                Aborted = true,
                AbortReason = $"Home provider init failed: {ex.Message}"
            };
        }

        // Start price provider
        Console.WriteLine("Starting price provider...");
        await using var priceProvider = new PriceProviderProcessManager(
            _config.PriceProviderExecutablePath!,
            _config.PriceProviderArguments ?? "",
            _config.PriceProviderTimeoutSeconds ?? 30);

        try
        {
            await priceProvider.StartAndInitAsync(startUtc, endUtc, _config.TimeZoneId!, ct);
        }
        catch (Exception ex)
        {
            return new SimulationResult
            {
                Aborted = true,
                AbortReason = $"Price provider init failed: {ex.Message}"
            };
        }

        Console.WriteLine($"Starting simulation: {startLocal:yyyy-MM-dd} to {endLocal:yyyy-MM-dd}, Region: {_config.Region}");
        Console.WriteLine($"Battery: {_config.BatteryCapacityKwh} kWh, Solar: {_config.SolarCapacityKw} kW, Inverter: {_config.InverterCapacityKw} kW");
        Console.WriteLine($"Reserve limit: {_config.ReserveLimit.Value} {(_config.ReserveLimit.Type == ReserveLimitType.Percent ? "%" : "kWh")}");
        Console.WriteLine();

        // Start VPP process
        await using var vppManager = new VppProcessManager(_config);

        try
        {
            await vppManager.StartAndHandshakeAsync(startUtc, endUtc, _config.TimeZoneId, ct);
        }
        catch (Exception ex)
        {
            return new SimulationResult
            {
                Aborted = true,
                AbortReason = $"VPP handshake failed: {ex.Message}"
            };
        }

        double intervalHours = _config.IntervalMinutes.Value / 60.0;
        var currentTime = startOffset;
        int totalIntervals = (int)((endOffset - startOffset).TotalMinutes / _config.IntervalMinutes.Value);
        int intervalCount = 0;
        int lastReportedMonth = 0;
        var intervals = new List<IntervalSnapshot>(totalIntervals);

        while (currentTime < endOffset)
        {
            ct.ThrowIfCancellationRequested();

            // 1. Get weather (providers use UTC)
            var currentTimeUtc = currentTime.ToUniversalTime();
            var weatherResponse = await weatherProvider.GetWeatherAsync(currentTimeUtc, ct);

            // 2. Get home consumption and solar generation from home provider
            var homeData = await homeProvider.GetHomeDataAsync(currentTimeUtc, weatherResponse, ct);
            double solarKw = Math.Min(homeData.SolarGenerationKw, _config.InverterCapacityKw!.Value);
            double consumptionKw = homeData.ConsumptionKw;

            // 3. Get prices from price provider
            var prices = await priceProvider.GetPricesAsync(currentTimeUtc, ct);
            double importPrice = prices.Dispatch.ImportPricePerKwh;
            double exportPrice = prices.Dispatch.ExportPricePerKwh;

            // 4. Net house position: solar minus consumption
            double intervalCost = 0;
            double totalGridExchangeKwh = 0;

            var houseBalance = IntervalEnergyBalance.ProcessHouseBalance(
                solarKw, consumptionKw, battery, intervalHours);

            if (houseBalance.GridImportKwh > 0)
            {
                ledger.RecordTrade(currentTime, houseBalance.GridImportKwh, importPrice, exportPrice);
                intervalCost += houseBalance.GridImportKwh * importPrice;
                totalGridExchangeKwh += houseBalance.GridImportKwh;
            }

            // 5. Send state to VPP (timestamps in UTC)
            var intervalMsg = new IntervalMessage
            {
                Timestamp = currentTimeUtc,
                IntervalMinutes = _config.IntervalMinutes.Value,
                Dispatch = new DispatchData
                {
                    ImportPricePerKwh = importPrice,
                    ExportPricePerKwh = exportPrice,
                },
                PreDispatch = prices.PreDispatch.Select(pd => new PreDispatchData
                {
                    Timestamp = pd.Timestamp,
                    ImportPricePerKwh = pd.ImportPricePerKwh,
                    ExportPricePerKwh = pd.ExportPricePerKwh,
                }).ToList(),
                House = new HouseState
                {
                    SolarGenerationKw = solarKw,
                    ConsumptionKw = consumptionKw,
                    BatteryChargePercent = battery.ChargePercent,
                    BatteryChargeKwh = battery.CurrentChargeKwh,
                },
            };

            // 6. Get VPP decision
            DecisionMessage decision;
            // Build weather response for VPP (if it requests weather)
            var weatherForVpp = new WeatherResponseMessage
            {
                Current = new WeatherData
                {
                    Timestamp = currentTimeUtc,
                    TemperatureCelsius = weatherResponse.Current.TemperatureCelsius,
                    CloudCoverPercent = weatherResponse.Current.CloudCoverPercent,
                    IsRaining = weatherResponse.Current.IsRaining,
                },
                Forecast = weatherResponse.Forecast.Select(f => new WeatherForecastData
                {
                    Timestamp = f.Timestamp,
                    TemperatureCelsius = f.TemperatureCelsius,
                    CloudCoverPercent = f.CloudCoverPercent,
                }).ToList(),
            };
            try
            {
                decision = await vppManager.SendIntervalAsync(intervalMsg, weatherForVpp, ct);
            }
            catch (Exception ex) when (ex is VppReserveLimitViolationException or VppStderrException or TimeoutException)
            {
                Console.Error.WriteLine(ex.Message);
                return new SimulationResult
                {
                    Aborted = true,
                    AbortReason = ex.Message,
                    CompetitionProfitLoss = ledger.CompetitionProfitLoss,
                    TrainingProfitLoss = ledger.TrainingProfitLoss,
                    TotalProfitLoss = ledger.TotalProfitLoss,
                    TotalImportKwh = ledger.TotalImportKwh,
                    TotalExportKwh = ledger.TotalExportKwh,
                    MonthlyBreakdown = ledger.GetMonthlyBreakdown(),
                    Intervals = intervals,
                };
            }

            // 8. Apply VPP grid exchange decision
            var vppExchange = IntervalEnergyBalance.ApplyVppExchange(
                decision.GridExchangeKw, _config.InverterCapacityKw!.Value,
                battery, intervalHours,
                houseBalance.BatteryKwhBefore, houseBalance.CurtailedSolarKwh,
                houseBalance.BatteryDeliveredKwh);

            if (vppExchange.ActualGridExchangeKwh > 0)
            {
                // Import
                ledger.RecordTrade(currentTime, vppExchange.ActualGridExchangeKwh, importPrice, exportPrice);
                intervalCost += vppExchange.ActualGridExchangeKwh * importPrice;
                totalGridExchangeKwh += vppExchange.ActualGridExchangeKwh;
            }
            else if (vppExchange.ActualGridExchangeKwh < 0)
            {
                // Export
                double exported = Math.Abs(vppExchange.ActualGridExchangeKwh);
                ledger.RecordTrade(currentTime, -exported, importPrice, exportPrice);
                intervalCost -= exported * exportPrice;
                totalGridExchangeKwh -= exported;
            }

            // Capture interval snapshot
            // BatteryFlowKwh: positive = discharge, negative = charge
            double batteryFlowKwh = houseBalance.BatteryKwhBefore - battery.CurrentChargeKwh;
            double solarKwh = solarKw * intervalHours;
            double consumptionKwh = consumptionKw * intervalHours;

            // Energy balance validation: solar + grid + battery_discharge = consumption + battery_charge + efficiency_losses
            // Rearranged: solar - consumption + grid + batteryFlow ≈ efficiency_losses (always >= 0)
            double balanceResidual = solarKwh - consumptionKwh + totalGridExchangeKwh + batteryFlowKwh;
            if (balanceResidual < -0.001)
            {
                throw new InvalidOperationException(
                    $"Energy balance violation at {currentTime:o}: " +
                    $"solar={solarKwh:F4} consumption={consumptionKwh:F4} grid={totalGridExchangeKwh:F4} " +
                    $"batteryFlow={batteryFlowKwh:F4} residual={balanceResidual:F4}");
            }

            intervals.Add(new IntervalSnapshot
            {
                Timestamp = currentTime,
                SolarKw = solarKw,
                ConsumptionKw = consumptionKw,
                SolarKwh = solarKwh,
                ConsumptionKwh = consumptionKwh,
                BatteryPercent = battery.ChargePercent,
                BatteryFlowKwh = batteryFlowKwh,
                ImportPricePerKwh = importPrice,
                ExportPricePerKwh = exportPrice,
                GridExchangeKwh = totalGridExchangeKwh,
                IntervalCost = intervalCost,
                TemperatureCelsius = weatherResponse.Current.TemperatureCelsius,
            });

            // Progress reporting
            intervalCount++;
            if (currentTime.Month != lastReportedMonth)
            {
                lastReportedMonth = currentTime.Month;
                double progress = (double)intervalCount / totalIntervals * 100;
                string period = ledger.IsTrainingPeriod(currentTime) ? " [TRAINING]" : "";
                Console.WriteLine($"  {currentTime:yyyy-MM} | Battery: {battery.ChargePercent:F1}% | P&L: ${-ledger.TotalProfitLoss:F2}{period} | {progress:F0}%");
            }

            currentTime = currentTime.AddMinutes(_config.IntervalMinutes.Value);
        }

        return new SimulationResult
        {
            CompetitionProfitLoss = ledger.CompetitionProfitLoss,
            TrainingProfitLoss = ledger.TrainingProfitLoss,
            TotalProfitLoss = ledger.TotalProfitLoss,
            TotalImportKwh = ledger.TotalImportKwh,
            TotalExportKwh = ledger.TotalExportKwh,
            MonthlyBreakdown = ledger.GetMonthlyBreakdown(),
            Intervals = intervals,
        };
    }
}
