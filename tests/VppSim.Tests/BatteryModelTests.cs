using VppSim.Models;

namespace VppSim.Tests;

public class BatteryModelTests
{
    private BatteryModel CreateBattery(double initialPercent = 50) =>
        new(capacityKwh: 13.5, maxChargeRateKw: 5.0, maxDischargeRateKw: 5.0,
            minSocPercent: 5, roundTripEfficiency: 0.90, inverterCapacityKw: 5.0,
            initialChargePercent: initialPercent);

    [Fact]
    public void InitialCharge_IsCorrect()
    {
        var battery = CreateBattery(50);
        Assert.Equal(50, battery.ChargePercent, 1);
        Assert.Equal(6.75, battery.CurrentChargeKwh, 2);
    }

    [Fact]
    public void Charge_RespectsCapacityLimit()
    {
        var battery = CreateBattery(95);
        double intervalHours = 5.0 / 60.0;
        // Try to charge way more than remaining capacity
        double consumed = battery.Charge(10, intervalHours);
        Assert.True(battery.ChargePercent <= 100.1, $"Should not exceed 100%, got {battery.ChargePercent:F2}%");
    }

    [Fact]
    public void Discharge_RespectsMinSoc()
    {
        var battery = CreateBattery(10); // 10%, min is 5%
        double intervalHours = 5.0 / 60.0;
        // Try to discharge more than available above minimum
        double delivered = battery.Discharge(10, intervalHours);
        Assert.True(battery.ChargePercent >= 4.9, $"Should not go below 5%, got {battery.ChargePercent:F2}%");
    }

    [Fact]
    public void Discharge_AtMinSoc_ReturnsZero()
    {
        var battery = CreateBattery(5); // Exactly at minimum
        double intervalHours = 5.0 / 60.0;
        double delivered = battery.Discharge(1, intervalHours);
        Assert.Equal(0, delivered);
    }

    [Fact]
    public void RoundTrip_HasEfficiencyLoss()
    {
        // Start at min SoC so we can track exactly what goes in and comes out
        var battery = CreateBattery(5); // At minimum SoC
        double intervalHours = 1.0;

        // Charge 2 kWh from source
        double consumed = battery.Charge(2.0, intervalHours);
        Assert.True(consumed > 0, "Should have charged some energy");

        // Discharge everything above min SoC
        double delivered = battery.Discharge(100.0, intervalHours);

        // Round trip efficiency should be ~90% (sqrt applied to each leg)
        Assert.True(delivered < consumed,
            $"Delivered ({delivered:F4}) should be < consumed ({consumed:F4}) due to round-trip efficiency loss");
        Assert.True(delivered > consumed * 0.85,
            $"Delivered ({delivered:F4}) should be > 85% of consumed ({consumed:F4}) — expected ~90% round-trip");
    }

    [Fact]
    public void Charge_RespectsMaxRate()
    {
        var battery = CreateBattery(20);
        double intervalHours = 5.0 / 60.0; // 5 minutes
        double maxPossible = 5.0 * intervalHours; // 5 kW * 5/60 hours = 0.4167 kWh

        double consumed = battery.Charge(100, intervalHours); // Try to charge way too much
        Assert.True(consumed <= maxPossible + 0.01, $"Consumed {consumed:F4} should be <= max {maxPossible:F4}");
    }
}
