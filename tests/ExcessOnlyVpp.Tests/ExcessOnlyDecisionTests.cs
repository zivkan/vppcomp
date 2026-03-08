using ExcessOnlyVpp;

namespace ExcessOnlyVpp.Tests;

public class ExcessOnlyDecisionTests
{
    private const double BatteryCapacity = 13.5;
    private const double BatteryFull = 13.5;
    private const double BatteryHalf = 6.75;

    [Fact]
    public void ExportLimitedToExcessSolar()
    {
        // Solar 5kW, consumption 2kW → excess is 3kW, export should be exactly -3kW
        double result = ExcessOnlyDecision.Decide(
            solarKw: 5.0, consumptionKw: 2.0,
            batteryChargeKwh: BatteryFull, batteryCapacityKwh: BatteryCapacity,
            exportPricePerKwh: 0.05);

        Assert.Equal(-3.0, result);
    }

    [Fact]
    public void ConsumptionExceedsSolar_NoExport()
    {
        // Solar 2kW, consumption 3kW → no excess, should not export
        double result = ExcessOnlyDecision.Decide(
            solarKw: 2.0, consumptionKw: 3.0,
            batteryChargeKwh: BatteryFull, batteryCapacityKwh: BatteryCapacity,
            exportPricePerKwh: 0.05);

        Assert.Equal(0, result);
    }

    [Fact]
    public void BatteryNotFull_NoExport()
    {
        double result = ExcessOnlyDecision.Decide(
            solarKw: 5.0, consumptionKw: 2.0,
            batteryChargeKwh: BatteryHalf, batteryCapacityKwh: BatteryCapacity,
            exportPricePerKwh: 0.05);

        Assert.Equal(0, result);
    }

    [Fact]
    public void ZeroExportPrice_NoExport()
    {
        double result = ExcessOnlyDecision.Decide(
            solarKw: 5.0, consumptionKw: 2.0,
            batteryChargeKwh: BatteryFull, batteryCapacityKwh: BatteryCapacity,
            exportPricePerKwh: 0);

        Assert.Equal(0, result);
    }

    [Fact]
    public void NegativeExportPrice_NoExport()
    {
        double result = ExcessOnlyDecision.Decide(
            solarKw: 5.0, consumptionKw: 2.0,
            batteryChargeKwh: BatteryFull, batteryCapacityKwh: BatteryCapacity,
            exportPricePerKwh: -0.05);

        Assert.Equal(0, result);
    }

    [Fact]
    public void BatteryJustBelowFull_NoExport()
    {
        // 0.02 kWh below capacity — outside the 0.01 tolerance
        double result = ExcessOnlyDecision.Decide(
            solarKw: 5.0, consumptionKw: 2.0,
            batteryChargeKwh: BatteryCapacity - 0.02, batteryCapacityKwh: BatteryCapacity,
            exportPricePerKwh: 0.05);

        Assert.Equal(0, result);
    }

    [Fact]
    public void BatteryWithinTolerance_Exports()
    {
        // 0.005 kWh below capacity — within the 0.01 tolerance
        double result = ExcessOnlyDecision.Decide(
            solarKw: 5.0, consumptionKw: 2.0,
            batteryChargeKwh: BatteryCapacity - 0.005, batteryCapacityKwh: BatteryCapacity,
            exportPricePerKwh: 0.05);

        Assert.Equal(-3.0, result);
    }

    [Fact]
    public void NoSolar_NoExport()
    {
        double result = ExcessOnlyDecision.Decide(
            solarKw: 0, consumptionKw: 0.5,
            batteryChargeKwh: BatteryFull, batteryCapacityKwh: BatteryCapacity,
            exportPricePerKwh: 0.05);

        Assert.Equal(0, result);
    }
}
