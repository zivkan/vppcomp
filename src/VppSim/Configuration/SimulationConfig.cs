namespace VppSim.Configuration;

public class SimulationConfig
{
    // Battery
    public double? BatteryCapacityKwh { get; set; }
    public double? MaxChargeRateKw { get; set; }
    public double? MaxDischargeRateKw { get; set; }
    public double? MinStateOfChargePercent { get; set; }
    public double? BatteryEfficiency { get; set; }
    public double? InitialChargePercent { get; set; }

    // Solar
    public double? SolarCapacityKw { get; set; }

    // Inverter
    public double? InverterCapacityKw { get; set; }

    // Reserve limit (owner's preference for minimum battery reserve)
    public ReserveLimit? ReserveLimit { get; set; }

    // Simulation period
    public DateTime? SimulationStartDate { get; set; }
    public DateTime? SimulationEndDate { get; set; }

    // Location
    public string? Region { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? TimeZoneId { get; set; }

    // VPP
    public string? VppExecutablePath { get; set; }
    public string? VppArguments { get; set; }
    public int? VppTimeoutSeconds { get; set; }

    // Price Provider
    public string? PriceProviderExecutablePath { get; set; }
    public string? PriceProviderArguments { get; set; }
    public int? PriceProviderTimeoutSeconds { get; set; }

    // Weather Provider
    public string? WeatherProviderExecutablePath { get; set; }
    public string? WeatherProviderArguments { get; set; }
    public int? WeatherProviderTimeoutSeconds { get; set; }

    // Home Provider
    public string? HomeProviderExecutablePath { get; set; }
    public string? HomeProviderArguments { get; set; }
    public int? HomeProviderTimeoutSeconds { get; set; }

    // Data
    public string? DataCacheDirectory { get; set; }

    // Simulation
    public int? IntervalMinutes { get; set; }
    public int? TrainingMonths { get; set; }

    public static string GetDefaultCacheDirectory()
    {
        // XDG_CACHE_HOME on Linux, LocalApplicationData on Windows/macOS
        string? xdgCache = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
        if (!string.IsNullOrEmpty(xdgCache))
            return Path.Combine(xdgCache, "zivkan", "vppcomp");

        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrEmpty(localAppData))
            return Path.Combine(localAppData, "zivkan", "vppcomp");

        // Fallback
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "zivkan", "vppcomp");
    }

    // Resolves the reserve limit to an absolute kWh value
    public double GetReserveLimitKwh()
    {
        return ReserveLimit!.Type == ReserveLimitType.Percent
            ? BatteryCapacityKwh!.Value * ReserveLimit.Value / 100.0
            : ReserveLimit.Value;
    }

    /// <summary>
    /// Validates that all required settings for a full simulation run are present.
    /// Returns a list of missing field names, or empty if all required fields are set.
    /// </summary>
    public List<string> GetMissingRequiredFields()
    {
        var missing = new List<string>();

        // Providers
        if (string.IsNullOrEmpty(VppExecutablePath)) missing.Add("vpp.path");
        if (string.IsNullOrEmpty(PriceProviderExecutablePath)) missing.Add("pricing.path");
        if (string.IsNullOrEmpty(WeatherProviderExecutablePath)) missing.Add("weather.path");
        if (string.IsNullOrEmpty(HomeProviderExecutablePath)) missing.Add("home.path");

        // Battery
        if (!BatteryCapacityKwh.HasValue) missing.Add("battery.capacityKwh");
        if (!MaxChargeRateKw.HasValue) missing.Add("battery.maxChargeRateKw");
        if (!MaxDischargeRateKw.HasValue) missing.Add("battery.maxDischargeRateKw");
        if (!BatteryEfficiency.HasValue) missing.Add("battery.efficiency");
        if (!InitialChargePercent.HasValue) missing.Add("battery.initialChargePercent");
        if (!MinStateOfChargePercent.HasValue) missing.Add("battery.minStateOfChargePercent");

        // Solar & Inverter
        if (!SolarCapacityKw.HasValue) missing.Add("solar.capacityKw");
        if (!InverterCapacityKw.HasValue) missing.Add("inverter.capacityKw");

        // Reserve limit
        if (ReserveLimit == null) missing.Add("reserveLimit");

        // Location
        if (string.IsNullOrEmpty(TimeZoneId)) missing.Add("location.timeZoneId");

        // Simulation period
        if (!SimulationStartDate.HasValue) missing.Add("simulation start date (simulation.year or simulation.startDate)");
        if (!SimulationEndDate.HasValue) missing.Add("simulation end date (simulation.year or simulation.endDate)");

        return missing;
    }
}

public enum ReserveLimitType
{
    Percent,
    Kwh
}

public class ReserveLimit
{
    public ReserveLimitType Type { get; set; }
    public double Value { get; set; }
}
