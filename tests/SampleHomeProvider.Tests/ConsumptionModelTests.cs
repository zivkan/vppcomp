using SampleHomeProvider;

namespace SampleHomeProvider.Tests;

public class ConsumptionModelTests
{
    private static DateTimeOffset MakeLocal(int year, int month, int day, int hour, int minute = 0)
    {
        // Use a fixed offset to ensure stable DayOfWeek
        return new DateTimeOffset(year, month, day, hour, minute, 0, TimeSpan.FromHours(10.5));
    }

    // 2025-01-13 is Monday, 2025-01-18 is Saturday
    [Theory]
    [InlineData(2, 0.2)]   // 2am - overnight
    [InlineData(5, 0.2)]   // 5am - overnight
    [InlineData(23, 0.2)]  // 11pm - overnight
    [InlineData(7, 0.8)]   // 7am - morning
    [InlineData(10, 0.3)]  // 10am weekday - daytime
    [InlineData(17, 1.0)]  // 5pm - evening
    [InlineData(20, 1.0)]  // 8pm - evening
    public void BaseLoad_WeekdayProfiles(int hour, double expectedKw)
    {
        // Monday 2025-01-13
        var timestamp = MakeLocal(2025, 1, 13, hour);
        double load = ConsumptionModel.GetBaseLoad(timestamp);
        Assert.Equal(expectedKw, load, 2);
    }

    [Fact]
    public void BaseLoad_WeekendDaytime_HigherThanWeekday()
    {
        // Saturday 2025-01-18 at 10am
        var weekend = MakeLocal(2025, 1, 18, 10);
        // Monday 2025-01-13 at 10am
        var weekday = MakeLocal(2025, 1, 13, 10);

        double weekendLoad = ConsumptionModel.GetBaseLoad(weekend);
        double weekdayLoad = ConsumptionModel.GetBaseLoad(weekday);

        Assert.Equal(0.8, weekendLoad, 2);
        Assert.Equal(0.3, weekdayLoad, 2);
        Assert.True(weekendLoad > weekdayLoad);
    }

    [Fact]
    public void HvacLoad_ComfortRange_Zero()
    {
        Assert.Equal(0, ConsumptionModel.GetHvacLoad(20.0));
        Assert.Equal(0, ConsumptionModel.GetHvacLoad(22.5));
        Assert.Equal(0, ConsumptionModel.GetHvacLoad(25.0));
    }

    [Fact]
    public void HvacLoad_Cold_IncreasesWithDeviation()
    {
        double mild = ConsumptionModel.GetHvacLoad(18.0); // 2° below comfort
        double cold = ConsumptionModel.GetHvacLoad(10.0); // 10° below comfort
        double freezing = ConsumptionModel.GetHvacLoad(0.0); // 20° below comfort

        Assert.True(mild > 0, "Should have HVAC load below comfort");
        Assert.True(cold > mild, "Colder should use more HVAC");
        Assert.True(freezing > cold, "Freezing should use more HVAC");
    }

    [Fact]
    public void HvacLoad_Hot_IncreasesWithDeviation()
    {
        double warm = ConsumptionModel.GetHvacLoad(28.0); // 3° above comfort
        double hot = ConsumptionModel.GetHvacLoad(35.0); // 10° above comfort
        double extreme = ConsumptionModel.GetHvacLoad(42.0); // 17° above comfort

        Assert.True(warm > 0, "Should have HVAC load above comfort");
        Assert.True(hot > warm, "Hotter should use more HVAC");
        Assert.True(extreme > hot, "Extreme heat should use more HVAC");
    }

    [Fact]
    public void HvacLoad_CappedAtMaximum()
    {
        double extremeCold = ConsumptionModel.GetHvacLoad(-10.0);
        double extremeHot = ConsumptionModel.GetHvacLoad(50.0);

        Assert.Equal(2.5, extremeCold, 2);
        Assert.Equal(2.5, extremeHot, 2);
    }

    [Fact]
    public void TotalConsumption_MildDay_IsBaseLoadOnly()
    {
        var timestamp = MakeLocal(2025, 1, 13, 14); // Monday 2pm, weekday daytime
        double consumption = ConsumptionModel.GetConsumption(timestamp, 22.0); // Comfortable temp

        Assert.Equal(0.3, consumption, 2); // Just base load
    }

    [Fact]
    public void TotalConsumption_HotDay_IncludesHvac()
    {
        var timestamp = MakeLocal(2025, 1, 13, 14); // Monday 2pm
        double consumption = ConsumptionModel.GetConsumption(timestamp, 38.0); // Very hot

        Assert.True(consumption > 0.3, "Should include HVAC on top of base load");
        Assert.True(consumption <= 0.3 + 2.5, "Should not exceed base + max HVAC");
    }

    [Fact]
    public void HvacLoad_Symmetric_HotAndCold()
    {
        // Same deviation from comfort band in each direction should give same HVAC load
        double coldLoad = ConsumptionModel.GetHvacLoad(15.0); // 5° below 20
        double hotLoad = ConsumptionModel.GetHvacLoad(30.0);  // 5° above 25

        Assert.Equal(coldLoad, hotLoad, 2);
    }
}
