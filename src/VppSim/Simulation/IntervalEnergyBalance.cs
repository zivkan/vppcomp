using VppSim.Models;

namespace VppSim.Simulation;

public record HouseBalanceResult(
    double GridImportKwh,
    double CurtailedSolarKwh,
    double BatteryKwhBefore,
    double BatteryDeliveredKwh);

public record VppExchangeResult(
    double ActualGridExchangeKwh);

public static class IntervalEnergyBalance
{
    /// <summary>
    /// Caps solar generation at inverter capacity.
    /// </summary>
    public static double CapSolarToInverter(double solarKw, double inverterCapacityKw)
    {
        return Math.Min(solarKw, inverterCapacityKw);
    }

    /// <summary>
    /// Processes the house energy balance: excess solar charges the battery,
    /// deficit draws from the battery, and unmet demand is imported from the grid.
    /// </summary>
    public static HouseBalanceResult ProcessHouseBalance(
        double solarKw,
        double consumptionKw,
        BatteryModel battery,
        double intervalHours)
    {
        double netHouseKw = solarKw - consumptionKw;
        double batteryKwhBefore = battery.CurrentChargeKwh;
        double curtailedSolarKwh = 0;
        double gridImportKwh = 0;
        double batteryDeliveredKwh = 0;

        if (netHouseKw > 0)
        {
            double excessKwh = netHouseKw * intervalHours;
            double actualCharged = battery.Charge(excessKwh, intervalHours);
            curtailedSolarKwh = excessKwh - actualCharged;
        }
        else if (netHouseKw < 0)
        {
            double deficitKwh = Math.Abs(netHouseKw) * intervalHours;
            double delivered = battery.Discharge(deficitKwh, intervalHours);
            batteryDeliveredKwh = delivered;
            double unmetKwh = deficitKwh - delivered;
            if (unmetKwh > 0)
            {
                gridImportKwh = unmetKwh;
            }
        }

        return new HouseBalanceResult(gridImportKwh, curtailedSolarKwh, batteryKwhBefore, batteryDeliveredKwh);
    }

    /// <summary>
    /// Applies the VPP grid exchange decision. For exports, limits to remaining
    /// inverter capacity and uses curtailed solar before discharging the battery.
    /// </summary>
    public static VppExchangeResult ApplyVppExchange(
        double vppGridExchangeKw,
        double inverterCapacityKw,
        BatteryModel battery,
        double intervalHours,
        double batteryKwhBefore,
        double curtailedSolarKwh,
        double batteryDeliveredKwh)
    {
        double gridExchangeKw = vppGridExchangeKw;

        if (gridExchangeKw < 0)
        {
            // Limit export to remaining inverter capacity based on delivered power
            double deliveredKwSoFar = batteryDeliveredKwh / intervalHours;
            double remainingInverterKw = inverterCapacityKw - deliveredKwSoFar;
            if (remainingInverterKw < 0) remainingInverterKw = 0;

            double requestedExportKw = Math.Abs(gridExchangeKw);
            double allowedExportKw = Math.Min(requestedExportKw, remainingInverterKw);
            gridExchangeKw = -allowedExportKw;
        }

        double gridExchangeKwh = gridExchangeKw * intervalHours;

        if (gridExchangeKw > 0)
        {
            // Import from grid → charge battery
            double actualCharged = battery.Charge(gridExchangeKwh, intervalHours);
            return new VppExchangeResult(actualCharged);
        }
        else if (gridExchangeKw < 0)
        {
            // Export to grid — use curtailed solar first, then battery
            double requestedKwh = Math.Abs(gridExchangeKwh);
            double fromSolar = Math.Min(requestedKwh, curtailedSolarKwh);
            double fromBattery = requestedKwh - fromSolar;
            double actualDischarged = fromBattery > 0 ? battery.Discharge(fromBattery, intervalHours) : 0;
            double totalExported = fromSolar + actualDischarged;
            return new VppExchangeResult(-totalExported);
        }

        return new VppExchangeResult(0);
    }
}
