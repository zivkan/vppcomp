namespace VppSim.Models;

public class BatteryModel
{
    private readonly double _capacityKwh;
    private readonly double _maxChargeRateKw;
    private readonly double _maxDischargeRateKw;
    private readonly double _minSocPercent;
    private readonly double _efficiency; // one-way efficiency (sqrt of round-trip)
    private readonly double _inverterCapacityKw;

    private double _currentChargeKwh;

    public BatteryModel(
        double capacityKwh,
        double maxChargeRateKw,
        double maxDischargeRateKw,
        double minSocPercent,
        double roundTripEfficiency,
        double inverterCapacityKw,
        double initialChargePercent)
    {
        _capacityKwh = capacityKwh;
        _maxChargeRateKw = maxChargeRateKw;
        _maxDischargeRateKw = maxDischargeRateKw;
        _minSocPercent = minSocPercent;
        _efficiency = Math.Sqrt(roundTripEfficiency); // split efficiency between charge and discharge
        _inverterCapacityKw = inverterCapacityKw;
        _currentChargeKwh = capacityKwh * initialChargePercent / 100.0;
    }

    public double CapacityKwh => _capacityKwh;
    public double CurrentChargeKwh => _currentChargeKwh;
    public double ChargePercent => (_currentChargeKwh / _capacityKwh) * 100.0;
    public double MinChargeKwh => _capacityKwh * _minSocPercent / 100.0;
    public double MaxChargeRateKw => _maxChargeRateKw;
    public double MaxDischargeRateKw => _maxDischargeRateKw;
    public double InverterCapacityKw => _inverterCapacityKw;

    /// <summary>
    /// Attempt to charge the battery. Returns actual energy stored (kWh).
    /// Accounts for charging efficiency loss and capacity limits.
    /// </summary>
    public double Charge(double energyKwh, double intervalHours)
    {
        if (energyKwh <= 0) return 0;

        // Limit by charge rate and inverter capacity
        double maxChargeKwh = Math.Min(_maxChargeRateKw, _inverterCapacityKw) * intervalHours;
        double attemptKwh = Math.Min(energyKwh, maxChargeKwh);

        // Apply charging efficiency (less energy actually stored)
        double storedKwh = attemptKwh * _efficiency;

        // Limit by available capacity
        double roomKwh = _capacityKwh - _currentChargeKwh;
        if (storedKwh > roomKwh)
        {
            storedKwh = roomKwh;
            attemptKwh = storedKwh / _efficiency; // adjust input energy
        }

        _currentChargeKwh += storedKwh;
        return attemptKwh; // return energy consumed from source
    }

    /// <summary>
    /// Attempt to discharge the battery. Returns actual energy delivered (kWh).
    /// Accounts for discharge efficiency loss and SoC limits.
    /// </summary>
    public double Discharge(double requestedKwh, double intervalHours)
    {
        if (requestedKwh <= 0) return 0;

        // Limit by discharge rate and inverter capacity
        double maxDischargeKwh = Math.Min(_maxDischargeRateKw, _inverterCapacityKw) * intervalHours;
        double attemptKwh = Math.Min(requestedKwh, maxDischargeKwh);

        // Calculate energy drawn from battery (before efficiency loss)
        double drawnKwh = attemptKwh / _efficiency;

        // Limit by minimum SoC
        double availableKwh = _currentChargeKwh - MinChargeKwh;
        if (availableKwh <= 0) return 0;

        if (drawnKwh > availableKwh)
        {
            drawnKwh = availableKwh;
            attemptKwh = drawnKwh * _efficiency; // adjust delivered energy
        }

        _currentChargeKwh -= drawnKwh;
        return attemptKwh; // return energy delivered to consumer/grid
    }

    /// <summary>
    /// Check if the battery can discharge (is above minimum SoC).
    /// </summary>
    public bool CanDischarge() => _currentChargeKwh > MinChargeKwh;

    /// <summary>
    /// Check if the battery can accept more charge.
    /// </summary>
    public bool CanCharge() => _currentChargeKwh < _capacityKwh;
}
