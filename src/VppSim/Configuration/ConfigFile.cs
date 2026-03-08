using System.Text.Json;
using System.Text.Json.Serialization;

namespace VppSim.Configuration;

/// <summary>
/// JSON config file model. All sections are optional — unset values use SimulationConfig defaults.
/// Paths are resolved relative to the config file's directory.
/// </summary>
public class ConfigFile
{
    [JsonPropertyName("vpp")]
    public ProcessConfig? Vpp { get; set; }

    [JsonPropertyName("pricing")]
    public ProcessConfig? Pricing { get; set; }

    [JsonPropertyName("weather")]
    public ProcessConfig? Weather { get; set; }

    [JsonPropertyName("home")]
    public ProcessConfig? Home { get; set; }

    [JsonPropertyName("battery")]
    public BatteryConfig? Battery { get; set; }

    [JsonPropertyName("solar")]
    public SolarConfig? Solar { get; set; }

    [JsonPropertyName("inverter")]
    public InverterConfig? Inverter { get; set; }

    [JsonPropertyName("reserveLimit")]
    public ReserveLimitConfig? ReserveLimitSetting { get; set; }

    [JsonPropertyName("location")]
    public LocationConfig? Location { get; set; }

    [JsonPropertyName("simulation")]
    public SimulationPeriodConfig? Simulation { get; set; }

    [JsonPropertyName("dataCacheDirectory")]
    public string? DataCacheDirectory { get; set; }

    public static ConfigFile Load(string path)
    {
        var json = File.ReadAllText(path);
        var config = JsonSerializer.Deserialize<ConfigFile>(json, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        });
        return config ?? throw new InvalidOperationException($"Failed to parse config file: {path}");
    }

    /// <summary>
    /// Convert to a SimulationConfig, resolving paths relative to the config file's directory.
    /// </summary>
    public SimulationConfig ToSimulationConfig(string configFileDirectory)
    {
        var config = new SimulationConfig();

        if (Vpp != null)
        {
            config.VppExecutablePath = ResolvePath(configFileDirectory, Vpp.Path);
            config.VppArguments = Vpp.Args;
            config.VppTimeoutSeconds = Vpp.TimeoutSeconds;
        }

        if (Pricing != null)
        {
            config.PriceProviderExecutablePath = ResolvePath(configFileDirectory, Pricing.Path);
            config.PriceProviderArguments = Pricing.Args;
            config.PriceProviderTimeoutSeconds = Pricing.TimeoutSeconds;
        }

        if (Weather != null)
        {
            config.WeatherProviderExecutablePath = ResolvePath(configFileDirectory, Weather.Path);
            config.WeatherProviderArguments = Weather.Args;
            config.WeatherProviderTimeoutSeconds = Weather.TimeoutSeconds;
        }

        if (Home != null)
        {
            config.HomeProviderExecutablePath = ResolvePath(configFileDirectory, Home.Path);
            config.HomeProviderArguments = Home.Args;
            config.HomeProviderTimeoutSeconds = Home.TimeoutSeconds;
        }

        if (Battery != null)
        {
            config.BatteryCapacityKwh = Battery.CapacityKwh;
            config.MaxChargeRateKw = Battery.MaxChargeRateKw;
            config.MaxDischargeRateKw = Battery.MaxDischargeRateKw;
            config.BatteryEfficiency = Battery.Efficiency;
            config.InitialChargePercent = Battery.InitialChargePercent;
            config.MinStateOfChargePercent = Battery.MinStateOfChargePercent;
        }

        if (Solar != null)
        {
            config.SolarCapacityKw = Solar.CapacityKw;
        }

        if (Inverter != null)
        {
            config.InverterCapacityKw = Inverter.CapacityKw;
        }

        if (ReserveLimitSetting != null)
        {
            var type = ReserveLimitSetting.Type?.ToLowerInvariant() switch
            {
                "kwh" => ReserveLimitType.Kwh,
                _ => ReserveLimitType.Percent,
            };
            config.ReserveLimit = new ReserveLimit { Type = type, Value = ReserveLimitSetting.Value ?? 20 };
        }

        if (Location != null)
        {
            config.Region = Location.Region;
            config.Latitude = Location.Latitude;
            config.Longitude = Location.Longitude;
            config.TimeZoneId = Location.TimeZoneId;
        }

        if (Simulation != null)
        {
            if (Simulation.Year.HasValue)
            {
                config.SimulationStartDate = new DateTime(Simulation.Year.Value, 1, 1);
                config.SimulationEndDate = new DateTime(Simulation.Year.Value + 1, 1, 1);
            }
            if (Simulation.StartDate != null) config.SimulationStartDate = DateTime.Parse(Simulation.StartDate);
            if (Simulation.EndDate != null) config.SimulationEndDate = DateTime.Parse(Simulation.EndDate);
            config.IntervalMinutes = Simulation.IntervalMinutes;
            config.TrainingMonths = Simulation.TrainingMonths;
        }

        if (DataCacheDirectory != null)
        {
            config.DataCacheDirectory = ResolvePath(configFileDirectory, DataCacheDirectory);
        }

        return config;
    }

    private static string ResolvePath(string baseDirectory, string? path)
    {
        if (string.IsNullOrEmpty(path)) return "";
        if (Path.IsPathRooted(path)) return path;
        return Path.GetFullPath(Path.Combine(baseDirectory, path));
    }
}

public class ProcessConfig
{
    [JsonPropertyName("path")]
    public string? Path { get; set; }

    [JsonPropertyName("args")]
    public string? Args { get; set; }

    [JsonPropertyName("timeoutSeconds")]
    public int? TimeoutSeconds { get; set; }
}

public class BatteryConfig
{
    [JsonPropertyName("capacityKwh")]
    public double? CapacityKwh { get; set; }

    [JsonPropertyName("maxChargeRateKw")]
    public double? MaxChargeRateKw { get; set; }

    [JsonPropertyName("maxDischargeRateKw")]
    public double? MaxDischargeRateKw { get; set; }

    [JsonPropertyName("efficiency")]
    public double? Efficiency { get; set; }

    [JsonPropertyName("initialChargePercent")]
    public double? InitialChargePercent { get; set; }

    [JsonPropertyName("minStateOfChargePercent")]
    public double? MinStateOfChargePercent { get; set; }
}

public class SolarConfig
{
    [JsonPropertyName("capacityKw")]
    public double? CapacityKw { get; set; }
}

public class InverterConfig
{
    [JsonPropertyName("capacityKw")]
    public double? CapacityKw { get; set; }
}

public class ReserveLimitConfig
{
    [JsonPropertyName("type")]
    public string? Type { get; set; }

    [JsonPropertyName("value")]
    public double? Value { get; set; }
}

public class LocationConfig
{
    [JsonPropertyName("region")]
    public string? Region { get; set; }

    [JsonPropertyName("latitude")]
    public double? Latitude { get; set; }

    [JsonPropertyName("longitude")]
    public double? Longitude { get; set; }

    [JsonPropertyName("timeZoneId")]
    public string? TimeZoneId { get; set; }
}

public class SimulationPeriodConfig
{
    [JsonPropertyName("year")]
    public int? Year { get; set; }

    [JsonPropertyName("startDate")]
    public string? StartDate { get; set; }

    [JsonPropertyName("endDate")]
    public string? EndDate { get; set; }

    [JsonPropertyName("intervalMinutes")]
    public int? IntervalMinutes { get; set; }

    [JsonPropertyName("trainingMonths")]
    public int? TrainingMonths { get; set; }
}
