using SampleRetailerProvider;

namespace SampleRetailerProvider.Tests;

public class TimeOfUsePricingTests
{
    // Use Adelaide timezone (ACST UTC+9:30 / ACDT UTC+10:30)
    private static readonly TimeZoneInfo AdelaideTz = TimeZoneInfo.FindSystemTimeZoneById("Cen. Australia Standard Time");

    private static DateTimeOffset MakeUtc(int hour) =>
        new DateTimeOffset(2025, 1, 15, hour, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, 0.55)]   // midnight local → peak
    [InlineData(1, 0.25)]   // 1am → off-peak
    [InlineData(3, 0.25)]   // 3am → off-peak
    [InlineData(5, 0.25)]   // 5am → off-peak
    [InlineData(6, 0.55)]   // 6am → peak
    [InlineData(9, 0.55)]   // 9am → peak
    [InlineData(10, 0.35)]  // 10am → shoulder
    [InlineData(12, 0.35)]  // noon → shoulder
    [InlineData(14, 0.35)]  // 2pm → shoulder
    [InlineData(15, 0.55)]  // 3pm → peak
    [InlineData(18, 0.55)]  // 6pm → peak
    [InlineData(22, 0.55)]  // 10pm → peak
    [InlineData(23, 0.55)]  // 11pm → peak
    public void GetImportPrice_LocalHours_CorrectTariff(int localHour, double expectedPrice)
    {
        // Create a timestamp that is localHour in Adelaide time
        // Adelaide is UTC+10:30 in summer (ACDT)
        var localTime = new DateTimeOffset(2025, 1, 15, localHour, 0, 0, TimeSpan.FromHours(10.5));
        var utcTime = localTime.ToUniversalTime();

        double price = TimeOfUsePricing.GetImportPrice(utcTime, AdelaideTz);
        Assert.Equal(expectedPrice, price);
    }

    [Fact]
    public void GetImportPrice_BoundaryAt10am_IsShoulder()
    {
        var localTime = new DateTimeOffset(2025, 1, 15, 10, 0, 0, TimeSpan.FromHours(10.5));
        double price = TimeOfUsePricing.GetImportPrice(localTime.ToUniversalTime(), AdelaideTz);
        Assert.Equal(0.35, price);
    }

    [Fact]
    public void GetImportPrice_BoundaryAt3pm_IsPeak()
    {
        var localTime = new DateTimeOffset(2025, 1, 15, 15, 0, 0, TimeSpan.FromHours(10.5));
        double price = TimeOfUsePricing.GetImportPrice(localTime.ToUniversalTime(), AdelaideTz);
        Assert.Equal(0.55, price);
    }

    [Fact]
    public void ExportPrice_IsConstant()
    {
        Assert.Equal(0.02, TimeOfUsePricing.ExportPricePerKwh);
    }
}
