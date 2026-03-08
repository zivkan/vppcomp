using SampleHomeProvider;

namespace SampleHomeProvider.Tests;

public class SolarModelTests
{
    private const double AdelaideLatitude = -34.93;
    private const double SolarCapacityKw = 6.6;

    [Fact]
    public void NightTime_ReturnsZero()
    {
        // 2am local time
        var timestamp = new DateTimeOffset(2025, 1, 15, 2, 0, 0, TimeSpan.FromHours(10.5));
        double solar = SolarModel.GetSolarGeneration(timestamp, SolarCapacityKw, AdelaideLatitude, 0, false);
        Assert.Equal(0, solar);
    }

    [Fact]
    public void SolarNoon_ClearSky_NearCapacity()
    {
        // Summer solstice, solar noon — should produce near capacity
        var timestamp = new DateTimeOffset(2025, 1, 1, 12, 0, 0, TimeSpan.FromHours(10.5));
        double solar = SolarModel.GetSolarGeneration(timestamp, SolarCapacityKw, AdelaideLatitude, 0, false);
        Assert.True(solar > SolarCapacityKw * 0.5, $"Expected significant output at noon, got {solar:F2} kW");
        Assert.True(solar <= SolarCapacityKw, $"Should not exceed capacity, got {solar:F2} kW");
    }

    [Fact]
    public void WinterNoon_LowerThanSummerNoon()
    {
        // Adelaide winter (June) vs summer (January) at noon
        var summer = new DateTimeOffset(2025, 1, 15, 12, 0, 0, TimeSpan.FromHours(10.5));
        var winter = new DateTimeOffset(2025, 6, 15, 12, 0, 0, TimeSpan.FromHours(10.5));

        double summerSolar = SolarModel.GetClearSkyOutput(summer, SolarCapacityKw, AdelaideLatitude);
        double winterSolar = SolarModel.GetClearSkyOutput(winter, SolarCapacityKw, AdelaideLatitude);

        Assert.True(winterSolar < summerSolar,
            $"Winter noon ({winterSolar:F2}) should be less than summer noon ({summerSolar:F2})");
    }

    [Fact]
    public void MorningLessThanNoon()
    {
        var morning = new DateTimeOffset(2025, 1, 15, 8, 0, 0, TimeSpan.FromHours(10.5));
        var noon = new DateTimeOffset(2025, 1, 15, 12, 0, 0, TimeSpan.FromHours(10.5));

        double morningOutput = SolarModel.GetClearSkyOutput(morning, SolarCapacityKw, AdelaideLatitude);
        double noonOutput = SolarModel.GetClearSkyOutput(noon, SolarCapacityKw, AdelaideLatitude);

        Assert.True(morningOutput < noonOutput,
            $"Morning ({morningOutput:F2}) should be less than noon ({noonOutput:F2})");
    }

    [Fact]
    public void ClearSkyOutput_NeverExceedsCapacity()
    {
        // Check every hour of a summer day
        for (int hour = 0; hour < 24; hour++)
        {
            var timestamp = new DateTimeOffset(2025, 1, 15, hour, 0, 0, TimeSpan.FromHours(10.5));
            double output = SolarModel.GetClearSkyOutput(timestamp, SolarCapacityKw, AdelaideLatitude);
            Assert.True(output <= SolarCapacityKw + 0.01,
                $"Hour {hour}: output {output:F2} exceeds capacity {SolarCapacityKw}");
            Assert.True(output >= 0, $"Hour {hour}: output {output:F2} should not be negative");
        }
    }

    [Fact]
    public void WeatherFactor_ClearSky_ReturnsOne()
    {
        double factor = SolarModel.GetWeatherFactor(0, false);
        Assert.Equal(1.0, factor);
    }

    [Fact]
    public void WeatherFactor_FullCloud_Reduced()
    {
        double factor = SolarModel.GetWeatherFactor(100, false);
        Assert.True(factor < 0.2, $"Full cloud cover factor should be very low, got {factor:F2}");
        Assert.True(factor >= 0.10, "Factor should not go below 0.10 minimum");
    }

    [Fact]
    public void WeatherFactor_Rain_VeryReduced()
    {
        double factor = SolarModel.GetWeatherFactor(80, true);
        Assert.True(factor <= 0.15, $"Rain factor should be very low, got {factor:F2}");
        Assert.True(factor >= 0.10, "Rain factor should not go below 0.10 minimum");
    }

    [Fact]
    public void WeatherFactor_PartialCloud_ReducedButSignificant()
    {
        double factor = SolarModel.GetWeatherFactor(50, false);
        Assert.True(factor > 0.5 && factor < 0.7,
            $"50% cloud cover should give moderate factor, got {factor:F2}");
    }

    [Fact]
    public void SolarGeneration_CloudsReduceOutput()
    {
        var noon = new DateTimeOffset(2025, 1, 15, 12, 0, 0, TimeSpan.FromHours(10.5));

        double clearSky = SolarModel.GetSolarGeneration(noon, SolarCapacityKw, AdelaideLatitude, 0, false);
        double cloudy = SolarModel.GetSolarGeneration(noon, SolarCapacityKw, AdelaideLatitude, 80, false);
        double rainy = SolarModel.GetSolarGeneration(noon, SolarCapacityKw, AdelaideLatitude, 80, true);

        Assert.True(cloudy < clearSky, "Cloudy output should be less than clear sky");
        Assert.True(rainy < cloudy, "Rainy output should be less than cloudy");
    }
}
