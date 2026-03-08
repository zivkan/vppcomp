using System.Text.Json;
using VppSim.Configuration;
using VppSim.HomeProvider;
using VppSim.PriceProvider;
using VppSim.Reporting;
using VppSim.Simulation;
using VppSim.Vpp;
using VppSim.WeatherProvider;

namespace VppSim;

public class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (args.Length == 0)
        {
            PrintUsage();
            return 1;
        }

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        return args[0].ToLowerInvariant() switch
        {
            "run" => await RunCommand(args[1..], cts.Token),
            "query" => await QueryCommand(args[1..], cts.Token),
            "--help" or "-h" => PrintUsage(),
            _ => PrintUnknownCommand(args[0]),
        };
    }

    // ──────────────────────────────────────────────────────────
    //  run subcommand
    // ──────────────────────────────────────────────────────────

    private static async Task<int> RunCommand(string[] args, CancellationToken ct)
    {
        string? configPath = null;
        string? reportPath = null;

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--help" or "-h":
                    PrintRunUsage();
                    return 0;
                case "--report":
                    if (i + 1 >= args.Length)
                    {
                        Console.Error.WriteLine("Error: --report requires a file path argument.");
                        PrintRunUsage();
                        return 1;
                    }
                    reportPath = args[++i];
                    break;
                default:
                    if (configPath != null)
                    {
                        Console.Error.WriteLine($"Unexpected argument: {args[i]}");
                        PrintRunUsage();
                        return 1;
                    }
                    configPath = args[i];
                    break;
            }
        }

        if (configPath == null)
        {
            // Default to vppsim.json in current directory
            configPath = "vppsim.json";
            if (!File.Exists(configPath))
            {
                Console.Error.WriteLine("Error: No config file specified and vppsim.json not found in current directory.");
                PrintRunUsage();
                return 1;
            }
        }

        if (!File.Exists(configPath))
        {
            Console.Error.WriteLine($"Error: Config file not found: {configPath}");
            return 1;
        }

        var configDir = Path.GetFullPath(Path.GetDirectoryName(configPath) ?? ".");
        var configFile = ConfigFile.Load(configPath);
        var config = configFile.ToSimulationConfig(configDir);

        var missingFields = config.GetMissingRequiredFields();
        if (missingFields.Count > 0)
        {
            Console.Error.WriteLine("Error: Missing required config settings:");
            foreach (var field in missingFields)
            {
                Console.Error.WriteLine($"  - {field}");
            }
            return 1;
        }

        var engine = new SimulationEngine(config);

        try
        {
            var result = await engine.RunAsync(ct);
            PrintReport(result, config);

            if (reportPath != null)
            {
                HtmlReportGenerator.Generate(result, config, reportPath);
                Console.WriteLine($"  HTML report written to: {Path.GetFullPath(reportPath)}");
            }

            return result.Aborted ? 1 : 0;
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("\nSimulation cancelled.");
            return 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"\nSimulation failed: {ex.Message}");
            return 1;
        }
    }

    // ──────────────────────────────────────────────────────────
    //  query subcommand
    // ──────────────────────────────────────────────────────────

    private static async Task<int> QueryCommand(string[] args, CancellationToken ct)
    {
        if (args.Length == 0)
        {
            PrintQueryUsage();
            return 1;
        }

        return args[0].ToLowerInvariant() switch
        {
            "weather" => await QueryWeatherCommand(args[1..], ct),
            "price" => await QueryPriceCommand(args[1..], ct),
            "home" => await QueryHomeCommand(args[1..], ct),
            "--help" or "-h" => PrintQueryUsage(),
            _ => PrintUnknownCommand($"query {args[0]}"),
        };
    }

    private static async Task<int> QueryWeatherCommand(string[] args, CancellationToken ct)
    {
        DateTimeOffset? timestamp = null;
        string? weatherProviderPath = null;
        string weatherProviderArgs = "";
        string? configPath = null;

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--timestamp":
                    timestamp = DateTimeOffset.Parse(args[++i]);
                    break;
                case "--weather-provider":
                    weatherProviderPath = args[++i];
                    break;
                case "--weather-provider-args":
                    weatherProviderArgs = args[++i];
                    break;
                case "--config":
                    configPath = args[++i];
                    break;
                case "--help":
                case "-h":
                    PrintQueryWeatherUsage();
                    return 0;
                default:
                    Console.Error.WriteLine($"Unknown argument: {args[i]}");
                    PrintQueryWeatherUsage();
                    return 1;
            }
        }

        // Load from config file if provided
        SimulationConfig? config = null;
        if (configPath != null && File.Exists(configPath))
        {
            var configDir = Path.GetFullPath(Path.GetDirectoryName(configPath) ?? ".");
            var configFile = ConfigFile.Load(configPath);
            config = configFile.ToSimulationConfig(configDir);
            weatherProviderPath ??= config.WeatherProviderExecutablePath;
            if (string.IsNullOrEmpty(weatherProviderArgs) && !string.IsNullOrEmpty(config.WeatherProviderArguments))
                weatherProviderArgs = config.WeatherProviderArguments;
        }

        if (timestamp == null || string.IsNullOrEmpty(weatherProviderPath))
        {
            Console.Error.WriteLine("Error: --timestamp and --weather-provider (or --config) are required.");
            PrintQueryWeatherUsage();
            return 1;
        }

        var tsUtc = timestamp.Value.ToUniversalTime();
        var start = new DateTimeOffset(tsUtc.Year, tsUtc.Month, 1, 0, 0, 0, TimeSpan.Zero);
        var end = start.AddMonths(2);
        var timeZoneId = config?.TimeZoneId ?? "UTC";

        await using var weatherProvider = new WeatherProviderProcessManager(weatherProviderPath, weatherProviderArgs);
        await weatherProvider.StartAndInitAsync(start, end, timeZoneId, ct);

        var weather = await weatherProvider.GetWeatherAsync(tsUtc, ct);

        var json = JsonSerializer.Serialize(weather, new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        });
        Console.WriteLine(json);
        return 0;
    }

    private static async Task<int> QueryPriceCommand(string[] args, CancellationToken ct)
    {
        DateTimeOffset? timestamp = null;
        string? priceProviderPath = null;
        string priceProviderArgs = "";
        string? configPath = null;

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--timestamp":
                    timestamp = DateTimeOffset.Parse(args[++i]);
                    break;
                case "--price-provider":
                    priceProviderPath = args[++i];
                    break;
                case "--price-provider-args":
                    priceProviderArgs = args[++i];
                    break;
                case "--config":
                    configPath = args[++i];
                    break;
                case "--help":
                case "-h":
                    PrintQueryPriceUsage();
                    return 0;
                default:
                    Console.Error.WriteLine($"Unknown argument: {args[i]}");
                    PrintQueryPriceUsage();
                    return 1;
            }
        }

        // Load from config file if provided
        SimulationConfig? config = null;
        if (configPath != null && File.Exists(configPath))
        {
            var configDir = Path.GetFullPath(Path.GetDirectoryName(configPath) ?? ".");
            var configFile = ConfigFile.Load(configPath);
            config = configFile.ToSimulationConfig(configDir);
            priceProviderPath ??= config.PriceProviderExecutablePath;
            if (string.IsNullOrEmpty(priceProviderArgs) && !string.IsNullOrEmpty(config.PriceProviderArguments))
                priceProviderArgs = config.PriceProviderArguments;
        }

        if (timestamp == null || string.IsNullOrEmpty(priceProviderPath))
        {
            Console.Error.WriteLine("Error: --timestamp and --price-provider (or --config) are required.");
            PrintQueryPriceUsage();
            return 1;
        }

        // Start price provider, init with a window around the timestamp (UTC)
        var tsUtc = timestamp.Value.ToUniversalTime();
        var start = new DateTimeOffset(tsUtc.Year, tsUtc.Month, 1, 0, 0, 0, TimeSpan.Zero);
        var end = start.AddMonths(2);
        var timeZoneId = config?.TimeZoneId ?? "UTC";

        await using var priceProvider = new PriceProviderProcessManager(priceProviderPath, priceProviderArgs);
        await priceProvider.StartAndInitAsync(start, end, timeZoneId, ct);

        var prices = await priceProvider.GetPricesAsync(tsUtc, ct);

        var json = JsonSerializer.Serialize(prices, new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        });
        Console.WriteLine(json);
        return 0;
    }

    private static async Task<int> QueryHomeCommand(string[] args, CancellationToken ct)
    {
        DateTimeOffset? timestamp = null;
        string? configPath = null;

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--timestamp":
                    timestamp = DateTimeOffset.Parse(args[++i]);
                    break;
                case "--config":
                    configPath = args[++i];
                    break;
                case "--help":
                case "-h":
                    PrintQueryHomeUsage();
                    return 0;
                default:
                    Console.Error.WriteLine($"Unknown argument: {args[i]}");
                    PrintQueryHomeUsage();
                    return 1;
            }
        }

        if (timestamp == null || configPath == null)
        {
            Console.Error.WriteLine("Error: --timestamp and --config are required.");
            PrintQueryHomeUsage();
            return 1;
        }

        if (!File.Exists(configPath))
        {
            Console.Error.WriteLine($"Error: Config file not found: {configPath}");
            return 1;
        }

        var configDir = Path.GetFullPath(Path.GetDirectoryName(configPath) ?? ".");
        var configFile = ConfigFile.Load(configPath);
        var config = configFile.ToSimulationConfig(configDir);

        if (string.IsNullOrEmpty(config.HomeProviderExecutablePath))
        {
            Console.Error.WriteLine("Error: Config file must specify home.path");
            return 1;
        }

        if (string.IsNullOrEmpty(config.WeatherProviderExecutablePath))
        {
            Console.Error.WriteLine("Error: Config file must specify weather.path (needed by home provider)");
            return 1;
        }

        var tsUtc = timestamp.Value.ToUniversalTime();
        var start = new DateTimeOffset(tsUtc.Year, tsUtc.Month, 1, 0, 0, 0, TimeSpan.Zero);
        var end = start.AddMonths(2);
        var timeZoneId = config.TimeZoneId;

        // Start weather provider (needed to service home provider's weather requests)
        await using var weatherProvider = new WeatherProviderProcessManager(
            config.WeatherProviderExecutablePath!, config.WeatherProviderArguments ?? "", config.WeatherProviderTimeoutSeconds ?? 30);
        await weatherProvider.StartAndInitAsync(start, end, timeZoneId ?? "UTC", ct);

        // Start home provider
        await using var homeProvider = new HomeProviderProcessManager(
            config.HomeProviderExecutablePath!, config.HomeProviderArguments ?? "", config.HomeProviderTimeoutSeconds ?? 30);
        await homeProvider.StartAndInitAsync(config.SolarCapacityKw!.Value, start, end, timeZoneId ?? "UTC", ct);

        // Get weather first (home provider will request it)
        var weather = await weatherProvider.GetWeatherAsync(tsUtc, ct);

        // Get home data
        var homeData = await homeProvider.GetHomeDataAsync(tsUtc, weather, ct);

        var json = JsonSerializer.Serialize(homeData, new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        });
        Console.WriteLine(json);
        return 0;
    }

    // ──────────────────────────────────────────────────────────
    //  Usage / help
    // ──────────────────────────────────────────────────────────

    private static int PrintUsage()
    {
        Console.WriteLine(@"VPP Energy Trading Simulator

Usage: VppSim <command> [options]

Commands:
  run                     Run the VPP simulation
  query weather           Query weather data for a timestamp/location
  query price             Query price data for a timestamp via a price provider
  query home              Query home consumption and solar generation for a timestamp

Use 'VppSim <command> --help' for more information about a command.");
        return 0;
    }

    private static int PrintUnknownCommand(string command)
    {
        Console.Error.WriteLine($"Unknown command: {command}");
        PrintUsage();
        return 1;
    }

    private static void PrintRunUsage()
    {
        Console.WriteLine(@"Usage: VppSim run [config.json] [--report <path>]

Runs the VPP energy trading simulation using settings from a JSON config file.
If no file is specified, looks for vppsim.json in the current directory.

Options:
  --report <path>          Write a detailed HTML report to the specified file

Config file example:
  {
    ""vpp"": { ""path"": ""path/to/vpp.exe"" },
    ""pricing"": { ""path"": ""path/to/provider.exe"" }
  }

Paths are resolved relative to the config file's directory.
See docs/config-file.md for full schema.");
    }

    private static int PrintQueryUsage()
    {
        Console.WriteLine(@"Usage: VppSim query <subcommand> [options]

Subcommands:
  weather                 Query weather data for a timestamp/location
  price                   Query price data for a timestamp via a price provider
  home                    Query home consumption and solar generation for a timestamp

Use 'VppSim query <subcommand> --help' for more information.");
        return 0;
    }

    private static void PrintQueryWeatherUsage()
    {
        Console.WriteLine(@"Usage: VppSim query weather --timestamp <datetime> [options]

Queries a weather provider for current conditions and a 24-hour forecast.
Returns the weather provider's JSON response.

Required:
  --timestamp <datetime>       ISO 8601 date/time (e.g. 2024-06-15T14:00:00+10:00)

Options:
  --config <file>              Load weather provider settings from config file
  --weather-provider <path>    Path to weather provider executable (overrides config)
  --weather-provider-args <a>  Arguments for weather provider (overrides config)
  --help, -h                   Show this help message");
    }

    private static void PrintQueryPriceUsage()
    {
        Console.WriteLine(@"Usage: VppSim query price --timestamp <datetime> [options]

Queries a price provider for dispatch and pre-dispatch prices at the given timestamp.
Returns the same price response JSON the simulator would receive.

Required:
  --timestamp <datetime>     ISO 8601 date/time (e.g. 2025-06-15T14:00:00+10:00)

Options:
  --config <file>            Load price provider settings from config file
  --price-provider <path>    Path to price provider executable (overrides config)
  --price-provider-args <a>  Arguments for price provider (overrides config)
  --help, -h                 Show this help message");
    }

    private static void PrintQueryHomeUsage()
    {
        Console.WriteLine(@"Usage: VppSim query home --timestamp <datetime> --config <file>

Queries a home provider for house consumption and solar generation at the given timestamp.
Requires a config file with both home and weather provider settings (the home provider
requests weather data from the simulator).

Required:
  --timestamp <datetime>     ISO 8601 date/time (e.g. 2025-06-15T14:00:00+10:00)
  --config <file>            Config file with home.path and weather.path

Options:
  --help, -h                 Show this help message");
    }

    // ──────────────────────────────────────────────────────────
    //  Report
    // ──────────────────────────────────────────────────────────

    private static void PrintReport(SimulationResult result, SimulationConfig config)
    {
        Console.WriteLine();
        Console.WriteLine("╔══════════════════════════════════════════════════════════════╗");
        Console.WriteLine("║              VPP ENERGY TRADING SIMULATION REPORT           ║");
        Console.WriteLine("╚══════════════════════════════════════════════════════════════╝");
        Console.WriteLine();

        if (result.Aborted)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"  ⚠ SIMULATION ABORTED: {result.AbortReason}");
            Console.ResetColor();
            Console.WriteLine();
        }

        Console.WriteLine($"  Region: {config.Region}    Period: {config.SimulationStartDate:yyyy-MM-dd} to {config.SimulationEndDate:yyyy-MM-dd}");
        Console.WriteLine($"  Battery: {config.BatteryCapacityKwh} kWh    Solar: {config.SolarCapacityKw} kW    Inverter: {config.InverterCapacityKw} kW");
        Console.WriteLine();

        // Competition result (the official score)
        Console.WriteLine("  ┌────────────────────────────────────────────────────┐");
        // P&L is stored as cost (positive = money spent). Negate for display: positive = profit, negative = loss.
        double competitionPL = -result.CompetitionProfitLoss;
        var competitionColor = competitionPL >= 0 ? ConsoleColor.Green : ConsoleColor.Red;
        Console.ForegroundColor = competitionColor;
        string competitionLabel = competitionPL >= 0 ? "PROFIT" : "LOSS";
        string competitionText = $"COMPETITION SCORE: ${competitionPL:F2} {competitionLabel}";
        Console.WriteLine($"  │  {competitionText,-50}│");
        Console.ResetColor();
        Console.WriteLine($"  │  {"(Months 2-12, excludes training period)",-50}│");
        Console.WriteLine("  └────────────────────────────────────────────────────┘");
        Console.WriteLine();

        Console.WriteLine($"  Training period P&L (Month 1):   ${-result.TrainingProfitLoss:F2}");
        Console.WriteLine($"  Full year P&L (all 12 months):   ${-result.TotalProfitLoss:F2}");
        Console.WriteLine($"  Total imported from grid:        {result.TotalImportKwh:F1} kWh");
        Console.WriteLine($"  Total exported to grid:          {result.TotalExportKwh:F1} kWh");
        Console.WriteLine();

        // Monthly breakdown
        Console.WriteLine("  Monthly Breakdown:");
        Console.WriteLine("  ┌───────────┬────────────┬────────────┬────────────┬──────────────┬───────────┐");
        Console.WriteLine("  │ Month     │ Import kWh │ Export kWh │   P&L ($)  │ Avg Buy $/kW │  Period   │");
        Console.WriteLine("  ├───────────┼────────────┼────────────┼────────────┼──────────────┼───────────┤");

        foreach (var month in result.MonthlyBreakdown)
        {
            string monthName = new DateTime(month.Year, month.Month, 1).ToString("yyyy-MM");
            string period = month.IsTraining ? "Training" : "Compete";
            double monthPL = -month.TotalCost;
            Console.Write("  │ ");
            Console.Write($"{monthName,-9} │ {month.TotalImportKwh,10:F1} │ {month.TotalExportKwh,10:F1} │ ");

            if (monthPL >= 0)
                Console.ForegroundColor = ConsoleColor.Green;
            else
                Console.ForegroundColor = ConsoleColor.Red;

            Console.Write($"{monthPL,10:F2}");
            Console.ResetColor();
            Console.Write($" │ {month.AverageBuyPrice,12:F2} │ ");

            if (month.IsTraining)
                Console.ForegroundColor = ConsoleColor.Yellow;

            Console.Write($"{period,-9}");
            Console.ResetColor();
            Console.WriteLine(" │");
        }

        Console.WriteLine("  └───────────┴────────────┴────────────┴────────────┴──────────────┴───────────┘");
        Console.WriteLine();

        // Note about cost convention
        Console.ForegroundColor = ConsoleColor.DarkGray;
        Console.WriteLine("  Note: Positive P&L = profit, negative P&L = loss");
        Console.ResetColor();
    }
}
