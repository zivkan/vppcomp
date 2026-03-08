namespace ExcessOnlyVpp;

public static class ExcessOnlyDecision
{
    public static double Decide(
        double solarKw, double consumptionKw,
        double batteryChargeKwh, double batteryCapacityKwh,
        double exportPricePerKwh)
    {
        double excessSolarKw = solarKw - consumptionKw;
        bool batteryFull = batteryChargeKwh >= batteryCapacityKwh - 0.01;

        if (batteryFull && excessSolarKw > 0 && exportPricePerKwh > 0)
        {
            return -excessSolarKw;
        }

        return 0;
    }
}
