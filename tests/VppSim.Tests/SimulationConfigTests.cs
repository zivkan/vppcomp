using VppSim.Configuration;

namespace VppSim.Tests;

public class SimulationConfigTests
{
    [Fact]
    public void GetReserveLimitKwh_PercentType_CalculatesCorrectly()
    {
        var config = new SimulationConfig
        {
            BatteryCapacityKwh = 13.5,
            ReserveLimit = new ReserveLimit { Type = ReserveLimitType.Percent, Value = 20 },
        };

        double result = config.GetReserveLimitKwh();
        Assert.Equal(2.7, result, 2); // 13.5 * 20 / 100 = 2.7
    }

    [Fact]
    public void GetReserveLimitKwh_KwhType_ReturnsDirectValue()
    {
        var config = new SimulationConfig
        {
            BatteryCapacityKwh = 13.5,
            ReserveLimit = new ReserveLimit { Type = ReserveLimitType.Kwh, Value = 3.0 },
        };

        double result = config.GetReserveLimitKwh();
        Assert.Equal(3.0, result);
    }

    [Fact]
    public void GetMissingRequiredFields_AllMissing_ReturnsAllFields()
    {
        var config = new SimulationConfig();
        var missing = config.GetMissingRequiredFields();

        Assert.Contains("vpp.path", missing);
        Assert.Contains("pricing.path", missing);
        Assert.Contains("weather.path", missing);
        Assert.Contains("home.path", missing);
        Assert.Contains("battery.capacityKwh", missing);
        Assert.Contains("battery.maxChargeRateKw", missing);
        Assert.Contains("battery.maxDischargeRateKw", missing);
        Assert.Contains("battery.efficiency", missing);
        Assert.Contains("battery.initialChargePercent", missing);
        Assert.Contains("battery.minStateOfChargePercent", missing);
        Assert.Contains("solar.capacityKw", missing);
        Assert.Contains("inverter.capacityKw", missing);
        Assert.Contains("reserveLimit", missing);
        Assert.Contains(missing, m => m.Contains("timeZoneId"));
        Assert.Contains(missing, m => m.Contains("start date"));
        Assert.Contains(missing, m => m.Contains("end date"));
    }

    [Fact]
    public void GetMissingRequiredFields_AllProvided_ReturnsEmpty()
    {
        var config = new SimulationConfig
        {
            VppExecutablePath = "vpp.exe",
            PriceProviderExecutablePath = "price.exe",
            WeatherProviderExecutablePath = "weather.exe",
            HomeProviderExecutablePath = "home.exe",
            BatteryCapacityKwh = 13.5,
            MaxChargeRateKw = 5.0,
            MaxDischargeRateKw = 5.0,
            BatteryEfficiency = 0.90,
            InitialChargePercent = 100,
            MinStateOfChargePercent = 5,
            SolarCapacityKw = 6.6,
            InverterCapacityKw = 5.0,
            ReserveLimit = new ReserveLimit { Type = ReserveLimitType.Percent, Value = 20 },
            TimeZoneId = "Australia/Adelaide",
            SimulationStartDate = new DateTime(2025, 1, 1),
            SimulationEndDate = new DateTime(2026, 1, 1),
        };

        var missing = config.GetMissingRequiredFields();
        Assert.Empty(missing);
    }

    [Fact]
    public void GetMissingRequiredFields_PartialConfig_ReturnsOnlyMissing()
    {
        var config = new SimulationConfig
        {
            VppExecutablePath = "vpp.exe",
            BatteryCapacityKwh = 13.5,
            SolarCapacityKw = 6.6,
        };

        var missing = config.GetMissingRequiredFields();

        Assert.DoesNotContain("vpp.path", missing);
        Assert.DoesNotContain("battery.capacityKwh", missing);
        Assert.DoesNotContain("solar.capacityKw", missing);

        Assert.Contains("pricing.path", missing);
        Assert.Contains("inverter.capacityKw", missing);
    }
}
