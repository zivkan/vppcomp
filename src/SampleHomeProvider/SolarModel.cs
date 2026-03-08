namespace SampleHomeProvider;

public static class SolarModel
{
    public static double GetSolarGeneration(
        DateTimeOffset localTimestamp, double capacityKw, double latitude,
        double cloudCoverPercent, bool isRaining)
    {
        double clearSky = GetClearSkyOutput(localTimestamp, capacityKw, latitude);
        double weatherFactor = GetWeatherFactor(cloudCoverPercent, isRaining);
        return clearSky * weatherFactor;
    }

    public static double GetClearSkyOutput(DateTimeOffset timestamp, double capacityKw, double latitude)
    {
        int dayOfYear = timestamp.DayOfYear;
        double hour = timestamp.Hour + timestamp.Minute / 60.0;

        double declination = 23.45 * Math.Sin(2 * Math.PI * (dayOfYear - 81) / 365.0);
        double declinationRad = declination * Math.PI / 180.0;
        double latitudeRad = latitude * Math.PI / 180.0;

        double hourAngle = (hour - 12.0) * 15.0;
        double hourAngleRad = hourAngle * Math.PI / 180.0;

        double sinElevation = Math.Sin(latitudeRad) * Math.Sin(declinationRad)
            + Math.Cos(latitudeRad) * Math.Cos(declinationRad) * Math.Cos(hourAngleRad);

        if (sinElevation <= 0)
            return 0;

        double airMassFactor = sinElevation > 0.1 ? sinElevation : sinElevation * (sinElevation / 0.1);
        return Math.Min(capacityKw * airMassFactor, capacityKw);
    }

    public static double GetWeatherFactor(double cloudCoverPercent, bool isRaining)
    {
        if (isRaining)
        {
            double rainFactor = 0.15 - (cloudCoverPercent / 100.0 * 0.05);
            return Math.Max(0.10, rainFactor);
        }

        double cloudFactor = 1.0 - (cloudCoverPercent / 100.0 * 0.85);
        return Math.Max(0.10, cloudFactor);
    }
}
