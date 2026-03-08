using VppSim.Models;
using VppSim.Simulation;

namespace VppSim.Tests;

public class IntervalEnergyBalanceTests
{
    private const double IntervalHours = 5.0 / 60.0; // 5-minute intervals
    private const double InverterCapacityKw = 5.0;

    private BatteryModel CreateBattery(double initialPercent = 50) =>
        new(capacityKwh: 13.5, maxChargeRateKw: 5.0, maxDischargeRateKw: 5.0,
            minSocPercent: 5, roundTripEfficiency: 0.90, inverterCapacityKw: InverterCapacityKw,
            initialChargePercent: initialPercent);

    [Fact]
    public void SolarCappedAtInverterCapacity()
    {
        double capped = IntervalEnergyBalance.CapSolarToInverter(8.0, InverterCapacityKw);
        Assert.Equal(InverterCapacityKw, capped);
    }

    [Fact]
    public void SolarBelowInverterCapacity_NotCapped()
    {
        double capped = IntervalEnergyBalance.CapSolarToInverter(3.0, InverterCapacityKw);
        Assert.Equal(3.0, capped);
    }

    [Fact]
    public void ExcessSolar_ChargesBattery()
    {
        var battery = CreateBattery(50);
        double before = battery.CurrentChargeKwh;

        var result = IntervalEnergyBalance.ProcessHouseBalance(
            solarKw: 4.0, consumptionKw: 1.0, battery, IntervalHours);

        Assert.True(battery.CurrentChargeKwh > before, "Battery should have charged");
        Assert.Equal(0, result.GridImportKwh);
    }

    [Fact]
    public void Deficit_DischargesBatteryThenImports()
    {
        var battery = CreateBattery(10); // Low battery
        double before = battery.CurrentChargeKwh;

        var result = IntervalEnergyBalance.ProcessHouseBalance(
            solarKw: 0, consumptionKw: 3.0, battery, IntervalHours);

        Assert.True(battery.CurrentChargeKwh < before, "Battery should have discharged");
        // At 10% with 5% min, there's limited discharge capacity, so some grid import expected
    }

    [Fact]
    public void FullBattery_CurtailsExcessSolar()
    {
        var battery = CreateBattery(100);

        var result = IntervalEnergyBalance.ProcessHouseBalance(
            solarKw: 4.0, consumptionKw: 1.0, battery, IntervalHours);

        double expectedCurtailed = 3.0 * IntervalHours; // 3kW excess * 5min
        Assert.True(result.CurtailedSolarKwh > 0, "Should have curtailed solar");
        Assert.Equal(expectedCurtailed, result.CurtailedSolarKwh, 3);
    }

    [Fact]
    public void ExportFromCurtailedSolar_DoesNotDischargeBattery()
    {
        // This is the bug that wasn't caught: when battery is full and VPP says
        // "export excess solar", it should use curtailed solar directly, not
        // discharge the battery.
        var battery = CreateBattery(100);

        // Step 1: House balance — excess solar curtailed because battery is full
        var houseResult = IntervalEnergyBalance.ProcessHouseBalance(
            solarKw: 4.0, consumptionKw: 1.0, battery, IntervalHours);

        double batteryAfterHouse = battery.CurrentChargeKwh;
        Assert.True(houseResult.CurtailedSolarKwh > 0, "Should have curtailed solar");

        // Step 2: VPP says export 3kW (the excess solar)
        var vppResult = IntervalEnergyBalance.ApplyVppExchange(
            vppGridExchangeKw: -3.0, InverterCapacityKw,
            battery, IntervalHours,
            houseResult.BatteryKwhBefore, houseResult.CurtailedSolarKwh,
            houseResult.BatteryDeliveredKwh);

        // Export should come from curtailed solar, not battery
        Assert.True(vppResult.ActualGridExchangeKwh < 0, "Should be exporting");
        Assert.Equal(batteryAfterHouse, battery.CurrentChargeKwh, 4);
    }

    [Fact]
    public void ExportExceedingCurtailedSolar_UsesBatteryForRemainder()
    {
        var battery = CreateBattery(100);

        var houseResult = IntervalEnergyBalance.ProcessHouseBalance(
            solarKw: 3.0, consumptionKw: 1.0, battery, IntervalHours);

        double batteryAfterHouse = battery.CurrentChargeKwh;

        // VPP requests 4kW export, but only 2kW is curtailed solar
        var vppResult = IntervalEnergyBalance.ApplyVppExchange(
            vppGridExchangeKw: -4.0, InverterCapacityKw,
            battery, IntervalHours,
            houseResult.BatteryKwhBefore, houseResult.CurtailedSolarKwh,
            houseResult.BatteryDeliveredKwh);

        Assert.True(vppResult.ActualGridExchangeKwh < 0, "Should be exporting");
        Assert.True(battery.CurrentChargeKwh < batteryAfterHouse,
            "Battery should have discharged for the portion beyond curtailed solar");
    }

    [Fact]
    public void HouseDeficitPlusExport_LimitedByInverterCapacity()
    {
        // Battery at 80%, solar = 0, consumption = 3kW → battery discharges 3kW for house
        // VPP requests 5kW export → remaining inverter = 5 - 3 = 2kW
        // Total battery discharge should not exceed inverter capacity (5kW)
        var battery = CreateBattery(80);

        var houseResult = IntervalEnergyBalance.ProcessHouseBalance(
            solarKw: 0, consumptionKw: 3.0, battery, IntervalHours);

        double batteryAfterHouse = battery.CurrentChargeKwh;

        var vppResult = IntervalEnergyBalance.ApplyVppExchange(
            vppGridExchangeKw: -5.0, InverterCapacityKw,
            battery, IntervalHours,
            houseResult.BatteryKwhBefore, houseResult.CurtailedSolarKwh,
            houseResult.BatteryDeliveredKwh);

        // Total delivered power from battery (house + VPP export) should not exceed inverter
        double houseDeliveredKw = houseResult.BatteryDeliveredKwh / IntervalHours;
        double exportedKwh = Math.Abs(vppResult.ActualGridExchangeKwh);
        double exportedKw = exportedKwh / IntervalHours;
        double totalDeliveredKw = houseDeliveredKw + exportedKw;
        Assert.True(totalDeliveredKw <= InverterCapacityKw + 0.01,
            $"Total delivered rate {totalDeliveredKw:F2} kW should not exceed inverter capacity {InverterCapacityKw} kW");

        // VPP export should be limited to ~2kW (5 - 3 house discharge)
        Assert.True(exportedKw <= 2.01,
            $"Export rate {exportedKw:F2} kW should be limited to ~2 kW remaining inverter capacity");
    }

    [Fact]
    public void VppImport_ChargesBattery()
    {
        var battery = CreateBattery(50);
        double before = battery.CurrentChargeKwh;

        var houseResult = IntervalEnergyBalance.ProcessHouseBalance(
            solarKw: 1.0, consumptionKw: 1.0, battery, IntervalHours);

        var vppResult = IntervalEnergyBalance.ApplyVppExchange(
            vppGridExchangeKw: 3.0, InverterCapacityKw,
            battery, IntervalHours,
            houseResult.BatteryKwhBefore, houseResult.CurtailedSolarKwh,
            houseResult.BatteryDeliveredKwh);

        Assert.True(vppResult.ActualGridExchangeKwh > 0, "Should be importing");
        Assert.True(battery.CurrentChargeKwh > before, "Battery should have charged");
    }

    [Fact]
    public void ZeroVppDecision_NoGridExchange()
    {
        var battery = CreateBattery(50);

        var houseResult = IntervalEnergyBalance.ProcessHouseBalance(
            solarKw: 1.0, consumptionKw: 1.0, battery, IntervalHours);

        var vppResult = IntervalEnergyBalance.ApplyVppExchange(
            vppGridExchangeKw: 0, InverterCapacityKw,
            battery, IntervalHours,
            houseResult.BatteryKwhBefore, houseResult.CurtailedSolarKwh,
            houseResult.BatteryDeliveredKwh);

        Assert.Equal(0, vppResult.ActualGridExchangeKwh);
    }

    [Fact]
    public void ConsecutiveIntervals_FullBatteryExport_NoBatteryOscillation()
    {
        // Simulates the oscillation bug over multiple intervals:
        // With full battery and excess solar, exporting should not cause
        // battery level to bounce up and down between intervals.
        var battery = CreateBattery(100);
        double solarKw = 4.0;
        double consumptionKw = 1.0;
        double exportKw = -3.0;

        double prevBatteryKwh = battery.CurrentChargeKwh;

        for (int i = 0; i < 6; i++)
        {
            var houseResult = IntervalEnergyBalance.ProcessHouseBalance(
                solarKw, consumptionKw, battery, IntervalHours);

            var vppResult = IntervalEnergyBalance.ApplyVppExchange(
                exportKw, InverterCapacityKw,
                battery, IntervalHours,
                houseResult.BatteryKwhBefore, houseResult.CurtailedSolarKwh,
                houseResult.BatteryDeliveredKwh);

            double batteryDelta = Math.Abs(battery.CurrentChargeKwh - prevBatteryKwh);
            Assert.True(batteryDelta < 0.01,
                $"Interval {i}: Battery should be stable, but changed by {batteryDelta:F4} kWh");

            prevBatteryKwh = battery.CurrentChargeKwh;
        }
    }
}
