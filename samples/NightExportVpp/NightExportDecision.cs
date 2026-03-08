namespace NightExportVpp;

public static class NightExportDecision
{
    public static double Decide(
        double solarGenerationKw, double batteryPercent,
        double exportPricePerKwh, double inverterCapacityKw,
        double reservePercent)
    {
        if (solarGenerationKw <= 0.01 && batteryPercent > reservePercent && exportPricePerKwh > 0)
        {
            return -inverterCapacityKw;
        }

        return 0;
    }
}
