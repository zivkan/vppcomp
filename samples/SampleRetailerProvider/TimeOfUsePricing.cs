namespace SampleRetailerProvider;

public static class TimeOfUsePricing
{
    public const double ExportPricePerKwh = 0.02;

    public static double GetImportPrice(DateTimeOffset timestamp, TimeZoneInfo timeZone)
    {
        var localTime = TimeZoneInfo.ConvertTime(timestamp, timeZone);
        int hour = localTime.Hour;

        // 10:00–14:59 → shoulder ($0.35/kWh)
        if (hour >= 10 && hour < 15)
            return 0.35;

        // 01:00–05:59 → off-peak ($0.25/kWh)
        if (hour >= 1 && hour < 6)
            return 0.25;

        // All other times → peak ($0.55/kWh)
        return 0.55;
    }
}
