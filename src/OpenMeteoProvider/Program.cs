// OpenMeteoProvider: Weather provider using the Open-Meteo historical weather API.
// Reads init/weatherRequest JSON from stdin, writes initAck/weatherResponse to stdout.

using System.Globalization;
using System.Text.Json;
using OpenMeteoProvider;

var jsonOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

// Parse CLI args
string? cacheDir = null;
double latitude = -33.87;
double longitude = 151.21;

for (int i = 0; i < args.Length; i++)
{
    switch (args[i].ToLowerInvariant())
    {
        case "--cache-dir": cacheDir = args[++i]; break;
        case "--latitude": latitude = double.Parse(args[++i]); break;
        case "--longitude": longitude = double.Parse(args[++i]); break;
    }
}
cacheDir ??= GetDefaultCacheDirectory();

// Read init message
var initLine = Console.ReadLine();
if (initLine == null) return;

var init = JsonSerializer.Deserialize<JsonElement>(initLine);
if (init.GetProperty("type").GetString() != "init")
{
    Console.Error.WriteLine($"Expected init message, got: {init.GetProperty("type").GetString()}");
    return;
}

var startDate = DateTimeOffset.Parse(init.GetProperty("startDate").GetString()!);
var endDate = DateTimeOffset.Parse(init.GetProperty("endDate").GetString()!);

// Preload weather data
var weatherDir = Path.Combine(cacheDir, "weather");
Directory.CreateDirectory(weatherDir);

var httpClient = new HttpClient();
var monthCache = new Dictionary<string, WeatherRecord[]>();

for (var date = new DateTime(startDate.Year, startDate.Month, 1);
     date < endDate.DateTime;
     date = date.AddMonths(1))
{
    await EnsureMonthLoadedAsync(date.Year, date.Month);
}

// Send init ack
Console.WriteLine(JsonSerializer.Serialize(new { type = "initAck" }));

// Process weather requests
string? line;
while ((line = Console.ReadLine()) != null)
{
    var msg = JsonSerializer.Deserialize<JsonElement>(line);
    var type = msg.GetProperty("type").GetString();

    if (type != "weatherRequest") continue;

    var timestamp = DateTimeOffset.Parse(msg.GetProperty("timestamp").GetString()!);

    var current = GetWeather(timestamp);

    // 24-hour forecast at hourly intervals
    var forecast = new List<object>();
    for (int h = 1; h <= 24; h++)
    {
        var futureTime = timestamp.AddHours(h);
        var futureWeather = GetWeather(futureTime);
        forecast.Add(new
        {
            timestamp = futureTime,
            temperatureCelsius = futureWeather.TemperatureCelsius,
            cloudCoverPercent = futureWeather.CloudCoverPercent,
            isRaining = futureWeather.IsRaining,
            rainfallMm = futureWeather.RainfallMm,
        });
    }

    var response = new
    {
        type = "weatherResponse",
        current = new
        {
            timestamp = timestamp,
            temperatureCelsius = current.TemperatureCelsius,
            cloudCoverPercent = current.CloudCoverPercent,
            isRaining = current.IsRaining,
            rainfallMm = current.RainfallMm,
        },
        forecast,
    };

    Console.WriteLine(JsonSerializer.Serialize(response, jsonOptions));
}

// ──────────────────────────────────────────────────────────
// Weather data loading (self-contained copy from WeatherDataProvider)
// ──────────────────────────────────────────────────────────

WeatherRecord GetWeather(DateTimeOffset timestamp)
{
    string monthKey = $"{timestamp.Year:D4}-{timestamp.Month:D2}";

    if (!monthCache.TryGetValue(monthKey, out var records))
    {
        records = LoadFromDiskCache(timestamp.Year, timestamp.Month);
        if (records != null)
        {
            monthCache[monthKey] = records;
        }
        else
        {
            return new WeatherRecord
            {
                Timestamp = timestamp,
                TemperatureCelsius = 22,
                CloudCoverPercent = 30,
                IsRaining = false,
                RainfallMm = 0,
            };
        }
    }

    int hourIndex = WeatherDataParser.GetHourIndex(timestamp);
    if (hourIndex >= 0 && hourIndex < records.Length)
    {
        var record = records[hourIndex];
        return WeatherDataParser.InterpolateRecord(record, timestamp, records, hourIndex);
    }

    return new WeatherRecord
    {
        Timestamp = timestamp,
        TemperatureCelsius = 22,
        CloudCoverPercent = 30,
        IsRaining = false,
        RainfallMm = 0,
    };
}

async Task EnsureMonthLoadedAsync(int year, int month)
{
    string monthKey = $"{year:D4}-{month:D2}";
    if (monthCache.ContainsKey(monthKey))
        return;

    var cached = LoadFromDiskCache(year, month);
    if (cached != null)
    {
        monthCache[monthKey] = cached;
        return;
    }

    var records = await DownloadMonthAsync(year, month);
    if (records != null)
    {
        monthCache[monthKey] = records;
    }
}

async Task<WeatherRecord[]?> DownloadMonthAsync(int year, int month)
{
    // Check if a recent download failure is cached
    var notFoundPath = GetNotFoundMarkerPath(year, month);
    if (File.Exists(notFoundPath) && File.GetLastWriteTimeUtc(notFoundPath) > DateTime.UtcNow.AddHours(-24))
    {
        return null;
    }

    var monthStart = new DateTime(year, month, 1);
    var monthEnd = monthStart.AddMonths(1).AddDays(-1);

    var url = $"https://archive-api.open-meteo.com/v1/archive?latitude={latitude.ToString(CultureInfo.InvariantCulture)}" +
              $"&longitude={longitude.ToString(CultureInfo.InvariantCulture)}" +
              $"&start_date={monthStart:yyyy-MM-dd}" +
              $"&end_date={monthEnd:yyyy-MM-dd}" +
              $"&hourly=temperature_2m,cloud_cover,rain" +
              $"&timezone=UTC";

    try
    {
        var response = await httpClient.GetAsync(url);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync();

        // Cache raw response to disk
        var cachePath = GetCacheFilePath(year, month);
        File.WriteAllText(cachePath, json);

        return WeatherDataParser.ParseOpenMeteoResponse(json);
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"Failed to download weather data for {year}-{month:D2}: {ex.Message}");
        File.WriteAllText(notFoundPath, "");
        return null;
    }
}

WeatherRecord[]? LoadFromDiskCache(int year, int month)
{
    var path = GetCacheFilePath(year, month);
    if (!File.Exists(path))
        return null;

    try
    {
        var json = File.ReadAllText(path);
        return WeatherDataParser.ParseOpenMeteoResponse(json);
    }
    catch
    {
        return null;
    }
}

string GetCacheFilePath(int year, int month) =>
    Path.Combine(weatherDir, $"weather_{latitude:F2}_{longitude:F2}_{year}_{month:D2}.json");

string GetNotFoundMarkerPath(int year, int month) =>
    Path.Combine(weatherDir, $".notfound_{latitude:F2}_{longitude:F2}_{year}_{month:D2}");

static string GetDefaultCacheDirectory()
{
    string? xdgCache = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
    if (!string.IsNullOrEmpty(xdgCache))
        return Path.Combine(xdgCache, "zivkan", "vppcomp");
    string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    if (!string.IsNullOrEmpty(localAppData))
        return Path.Combine(localAppData, "zivkan", "vppcomp");
    return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "zivkan", "vppcomp");
}
