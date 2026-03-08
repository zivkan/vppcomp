namespace SampleHomeProvider;

public static class ConsumptionModel
{
    public static double GetConsumption(DateTimeOffset localTimestamp, double temperatureCelsius)
    {
        return GetBaseLoad(localTimestamp) + GetHvacLoad(temperatureCelsius);
    }

    public static double GetBaseLoad(DateTimeOffset timestamp)
    {
        double hour = timestamp.Hour + timestamp.Minute / 60.0;
        bool isWeekend = timestamp.DayOfWeek == DayOfWeek.Saturday
            || timestamp.DayOfWeek == DayOfWeek.Sunday;

        if (hour >= 23 || hour < 6)
            return 0.2;
        if (hour < 9)
            return 0.8;
        if (hour < 16)
            return isWeekend ? 0.8 : 0.3;
        return 1.0;
    }

    public static double GetHvacLoad(double temperatureCelsius)
    {
        const double comfortLow = 20.0;
        const double comfortHigh = 25.0;
        const double maxHvacKw = 2.5;

        if (temperatureCelsius >= comfortLow && temperatureCelsius <= comfortHigh)
            return 0;

        if (temperatureCelsius < comfortLow)
        {
            double deviation = comfortLow - temperatureCelsius;
            return Math.Min(maxHvacKw, deviation / 15.0 * maxHvacKw);
        }
        else
        {
            double deviation = temperatureCelsius - comfortHigh;
            return Math.Min(maxHvacKw, deviation / 15.0 * maxHvacKw);
        }
    }
}
