using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using AusNEMProvider;

// AusNEMProvider: Price provider for Australia's National Electricity Market.
// Reads init/priceRequest JSON from stdin, writes initAck/priceResponse to stdout.
// Import and export prices are set to the same NEM wholesale RRP.

string region = "SA1";
string cacheDir = GetDefaultCacheDirectory();

// Parse CLI args
for (int i = 0; i < args.Length; i++)
{
    switch (args[i].ToLowerInvariant())
    {
        case "--region": region = args[++i]; break;
        case "--cache-dir": cacheDir = args[++i]; break;
    }
}

var jsonOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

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

// Preload NEM data
var downloader = new NemDataDownloader(cacheDir, region);
List<NemDispatchRecord> dispatchData;
List<NemPreDispatchRecord> preDispatchData;

try
{
    dispatchData = await downloader.GetDispatchDataAsync(startDate, endDate);
    preDispatchData = await downloader.GetPreDispatchDataAsync(startDate, endDate);
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Failed to load NEM data: {ex.Message}");
    return;
}

// Index dispatch data by 5-minute interval
var dispatchIndex = dispatchData
    .GroupBy(r => NemCsvParser.RoundToInterval(r.SettlementDate, 5))
    .ToDictionary(g => g.Key, g => g.First());

// Send init ack
Console.WriteLine(JsonSerializer.Serialize(new { type = "initAck" }));

// Process price requests
string? line;
while ((line = Console.ReadLine()) != null)
{
    var msg = JsonSerializer.Deserialize<JsonElement>(line);
    var type = msg.GetProperty("type").GetString();

    if (type != "priceRequest") continue;

    var timestamp = DateTimeOffset.Parse(msg.GetProperty("timestamp").GetString()!);
    var roundedTime = NemCsvParser.RoundToInterval(timestamp, 5);

    // Dispatch price (AEMO provides $/MWh, convert to $/kWh)
    var dispatch = dispatchIndex.GetValueOrDefault(roundedTime);
    double rrpPerKwh = (dispatch?.RegionalReferencePrice ?? 0) / 1000.0;

    // Pre-dispatch: next 24 hours, deduplicated by forecast time
    var preDispatch = preDispatchData
        .Where(pd => pd.ForecastTime > timestamp && pd.ForecastTime <= timestamp.AddHours(24))
        .GroupBy(pd => pd.ForecastTime)
        .Select(g => g.Last())
        .OrderBy(pd => pd.ForecastTime)
        .Select(pd => new
        {
            timestamp = pd.ForecastTime,
            importPricePerKwh = pd.RegionalReferencePrice / 1000.0,
            exportPricePerKwh = pd.RegionalReferencePrice / 1000.0,
        })
        .ToList();

    var response = new
    {
        type = "priceResponse",
        dispatch = new
        {
            importPricePerKwh = rrpPerKwh,
            exportPricePerKwh = rrpPerKwh,
        },
        preDispatch,
    };

    Console.WriteLine(JsonSerializer.Serialize(response, jsonOptions));
}

// Helper methods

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

// ──────────────────────────────────────────────────────────
// NEM data downloader (uses NemCsvParser for parsing)
// ──────────────────────────────────────────────────────────

class NemDataDownloader
{
    private readonly string _cacheDirectory;
    private readonly string _regionId;
    private readonly HttpClient _httpClient;

    private const string MmsdmBaseUrl =
        "https://www.nemweb.com.au/Data_Archive/Wholesale_Electricity/MMSDM/";

    public NemDataDownloader(string cacheDirectory, string regionId)
    {
        _cacheDirectory = cacheDirectory;
        _regionId = regionId;
        _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        Directory.CreateDirectory(_cacheDirectory);
    }

    public async Task<List<NemDispatchRecord>> GetDispatchDataAsync(
        DateTimeOffset startDate, DateTimeOffset endDate, CancellationToken ct = default)
    {
        var dispatchDir = Path.Combine(_cacheDirectory, "dispatch");
        Directory.CreateDirectory(dispatchDir);

        for (var date = new DateTime(startDate.Year, startDate.Month, 1);
             date <= endDate.Date;
             date = date.AddMonths(1))
        {
            await DownloadMmsdmTableIfNeededAsync("DISPATCHPRICE", "DISPATCHPRICE", date, "dispatch", ct);
        }

        var records = new List<NemDispatchRecord>();
        foreach (var file in Directory.GetFiles(dispatchDir, "*.csv", SearchOption.AllDirectories))
        {
            records.AddRange(ParseDispatchCsv(file));
        }

        return records
            .Where(r => r.SettlementDate >= startDate && r.SettlementDate <= endDate)
            .OrderBy(r => r.SettlementDate)
            .ToList();
    }

    public async Task<List<NemPreDispatchRecord>> GetPreDispatchDataAsync(
        DateTimeOffset startDate, DateTimeOffset endDate, CancellationToken ct = default)
    {
        var pdDir = Path.Combine(_cacheDirectory, "predispatch");
        Directory.CreateDirectory(pdDir);

        var downloadStart = new DateTime(startDate.Year, startDate.Month, 1).AddMonths(-1);
        for (var date = downloadStart;
             date <= endDate.Date;
             date = date.AddMonths(1))
        {
            await DownloadMmsdmTableIfNeededAsync("PREDISPATCHPRICE_D", "PREDISPATCHPRICE", date, "predispatch", ct);
        }

        var records = new List<NemPreDispatchRecord>();
        foreach (var file in Directory.GetFiles(pdDir, "*.csv", SearchOption.AllDirectories))
        {
            records.AddRange(ParsePreDispatchCsv(file));
        }

        return records
            .Where(r => r.ForecastTime >= startDate && r.ForecastTime <= endDate.AddHours(24))
            .OrderBy(r => r.ForecastTime)
            .ToList();
    }

    private async Task DownloadMmsdmTableIfNeededAsync(
        string oldTableName, string newTableName, DateTime monthStart, string subDir, CancellationToken ct)
    {
        var markerPath = Path.Combine(_cacheDirectory, subDir, $".cached_{monthStart:yyyyMM}");
        if (File.Exists(markerPath)) return;

        // Check if a recent 404 is cached (avoid re-requesting known failures)
        var notFoundPath = Path.Combine(_cacheDirectory, subDir, $".notfound_{monthStart:yyyyMM}");
        if (File.Exists(notFoundPath) && File.GetLastWriteTimeUtc(notFoundPath) > DateTime.UtcNow.AddHours(-24))
        {
            return;
        }

        var extractDir = Path.Combine(_cacheDirectory, subDir);
        Directory.CreateDirectory(extractDir);

        int year = monthStart.Year;
        string month = monthStart.Month.ToString("D2");
        string dateSuffix = $"{year}{month}010000";
        string basePath = $"{MmsdmBaseUrl}{year}/MMSDM_{year}_{month}/" +
                          "MMSDM_Historical_Data_SQLLoader/DATA/";

        var errors = new List<string>();
        int newFormatFilesDownloaded = 0;

        for (int fileNum = 1; ; fileNum++)
        {
            string fileId = $"FILE{fileNum:D2}";
            string urlFileName = $"PUBLIC_ARCHIVE%23{newTableName}%23{fileId}%23{dateSuffix}.zip";
            string displayName = $"PUBLIC_ARCHIVE#{newTableName}#{fileId}#{dateSuffix}.zip";
            string url = basePath + urlFileName;

            try
            {
                var response = await _httpClient.GetAsync(url, ct);

                if (!response.IsSuccessStatusCode)
                {
                    if (fileNum == 1) errors.Add($"{displayName}: HTTP {(int)response.StatusCode}");
                    break;
                }

                string localFileName = displayName.Replace('#', '_');
                var zipPath = Path.Combine(_cacheDirectory, localFileName);
                await using (var fs = File.Create(zipPath))
                {
                    await response.Content.CopyToAsync(fs, ct);
                }

                ZipFile.ExtractToDirectory(zipPath, extractDir, overwriteFiles: true);
                File.Delete(zipPath);
                newFormatFilesDownloaded++;
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested)
            {
                if (fileNum == 1) errors.Add($"{displayName}: timeout");
                break;
            }
            catch (HttpRequestException ex)
            {
                if (fileNum == 1) errors.Add($"{displayName}: {ex.Message}");
                break;
            }
        }

        if (newFormatFilesDownloaded > 0)
        {
            File.WriteAllText(markerPath, "");
            return;
        }

        {
            string displayName = $"PUBLIC_DVD_{oldTableName}_{dateSuffix}.zip";
            string url = basePath + displayName;

            try
            {
                var response = await _httpClient.GetAsync(url, ct);

                if (response.IsSuccessStatusCode)
                {
                    var zipPath = Path.Combine(_cacheDirectory, displayName);
                    await using (var fs = File.Create(zipPath))
                    {
                        await response.Content.CopyToAsync(fs, ct);
                    }

                    ZipFile.ExtractToDirectory(zipPath, extractDir, overwriteFiles: true);
                    File.Delete(zipPath);

                    File.WriteAllText(markerPath, "");
                    return;
                }

                errors.Add($"{displayName}: HTTP {(int)response.StatusCode}");
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested)
            {
                errors.Add($"{displayName}: timeout");
            }
            catch (HttpRequestException ex)
            {
                errors.Add($"{displayName}: {ex.Message}");
            }
        }

        var firstOfCurrentMonth = new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1);
        bool isRecentMonth = monthStart >= firstOfCurrentMonth.AddMonths(-1);
        if (isRecentMonth)
        {
            File.WriteAllText(notFoundPath, "");
            return;
        }

        throw new InvalidOperationException(
            $"Failed to download NEM {newTableName} data for {year}-{month}. " +
            $"Tried: {string.Join("; ", errors)}");
    }

    private List<NemDispatchRecord> ParseDispatchCsv(string filePath)
    {
        if (!File.Exists(filePath)) return new List<NemDispatchRecord>();
        var lines = File.ReadAllLines(filePath);
        return NemCsvParser.ParseDispatchCsv(lines, _regionId);
    }

    private List<NemPreDispatchRecord> ParsePreDispatchCsv(string filePath)
    {
        if (!File.Exists(filePath)) return new List<NemPreDispatchRecord>();
        var lines = File.ReadAllLines(filePath);
        return NemCsvParser.ParsePreDispatchCsv(lines, _regionId);
    }
}