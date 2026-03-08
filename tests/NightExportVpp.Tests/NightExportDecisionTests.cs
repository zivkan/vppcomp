using NightExportVpp;

namespace NightExportVpp.Tests;

public class NightExportDecisionTests
{
    private const double InverterKw = 5.0;
    private const double Reserve = 20.0;

    [Fact]
    public void Night_AboveReserve_PositivePrice_ExportsAtInverterCapacity()
    {
        double result = NightExportDecision.Decide(
            solarGenerationKw: 0, batteryPercent: 80,
            exportPricePerKwh: 0.10, inverterCapacityKw: InverterKw,
            reservePercent: Reserve);

        Assert.Equal(-InverterKw, result);
    }

    [Fact]
    public void Day_WithSolar_NoExport()
    {
        double result = NightExportDecision.Decide(
            solarGenerationKw: 3.0, batteryPercent: 80,
            exportPricePerKwh: 0.10, inverterCapacityKw: InverterKw,
            reservePercent: Reserve);

        Assert.Equal(0, result);
    }

    [Fact]
    public void NegligibleSolar_TreatedAsNight()
    {
        // 0.01 kW is the threshold — at or below should export
        double result = NightExportDecision.Decide(
            solarGenerationKw: 0.01, batteryPercent: 80,
            exportPricePerKwh: 0.10, inverterCapacityKw: InverterKw,
            reservePercent: Reserve);

        Assert.Equal(-InverterKw, result);
    }

    [Fact]
    public void JustAboveSolarThreshold_NoExport()
    {
        double result = NightExportDecision.Decide(
            solarGenerationKw: 0.02, batteryPercent: 80,
            exportPricePerKwh: 0.10, inverterCapacityKw: InverterKw,
            reservePercent: Reserve);

        Assert.Equal(0, result);
    }

    [Fact]
    public void BatteryAtReserve_NoExport()
    {
        double result = NightExportDecision.Decide(
            solarGenerationKw: 0, batteryPercent: 20,
            exportPricePerKwh: 0.10, inverterCapacityKw: InverterKw,
            reservePercent: Reserve);

        Assert.Equal(0, result);
    }

    [Fact]
    public void BatteryBelowReserve_NoExport()
    {
        double result = NightExportDecision.Decide(
            solarGenerationKw: 0, batteryPercent: 10,
            exportPricePerKwh: 0.10, inverterCapacityKw: InverterKw,
            reservePercent: Reserve);

        Assert.Equal(0, result);
    }

    [Fact]
    public void BatteryJustAboveReserve_Exports()
    {
        double result = NightExportDecision.Decide(
            solarGenerationKw: 0, batteryPercent: 20.1,
            exportPricePerKwh: 0.10, inverterCapacityKw: InverterKw,
            reservePercent: Reserve);

        Assert.Equal(-InverterKw, result);
    }

    [Fact]
    public void ZeroExportPrice_NoExport()
    {
        double result = NightExportDecision.Decide(
            solarGenerationKw: 0, batteryPercent: 80,
            exportPricePerKwh: 0, inverterCapacityKw: InverterKw,
            reservePercent: Reserve);

        Assert.Equal(0, result);
    }

    [Fact]
    public void NegativeExportPrice_NoExport()
    {
        double result = NightExportDecision.Decide(
            solarGenerationKw: 0, batteryPercent: 80,
            exportPricePerKwh: -0.05, inverterCapacityKw: InverterKw,
            reservePercent: Reserve);

        Assert.Equal(0, result);
    }

    [Fact]
    public void ExportAmount_MatchesInverterCapacity()
    {
        // With a 3kW inverter, export should be -3kW, not -5kW
        double result = NightExportDecision.Decide(
            solarGenerationKw: 0, batteryPercent: 80,
            exportPricePerKwh: 0.10, inverterCapacityKw: 3.0,
            reservePercent: Reserve);

        Assert.Equal(-3.0, result);
    }
}
