using System.Diagnostics;
using System.Text.Json;
using VppSim.WeatherProvider;

namespace VppSim.HomeProvider;

public class HomeProviderStderrException : Exception
{
    public HomeProviderStderrException(string stderrOutput)
        : base($"Home provider wrote to stderr: {stderrOutput}")
    {
    }
}

public class HomeProviderProcessManager : IAsyncDisposable
{
    private readonly string _executablePath;
    private readonly string _arguments;
    private readonly int _timeoutSeconds;
    private Process? _process;
    private StreamWriter? _stdin;
    private StreamReader? _stdout;
    private Task? _stderrMonitor;
    private HomeProviderStderrException? _stderrException;

    public HomeProviderProcessManager(string executablePath, string arguments = "", int timeoutSeconds = 30)
    {
        _executablePath = executablePath;
        _arguments = arguments;
        _timeoutSeconds = timeoutSeconds;
    }

    public async Task StartAndInitAsync(double solarCapacityKw, DateTimeOffset startDate, DateTimeOffset endDate, string timeZoneId, CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo
        {
            FileName = _executablePath,
            Arguments = _arguments,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        _process = Process.Start(psi)
            ?? throw new InvalidOperationException($"Failed to start home provider: {_executablePath}");

        _stdin = _process.StandardInput;
        _stdout = _process.StandardOutput;
        _stdin.AutoFlush = true;

        _stderrMonitor = Task.Run(async () =>
        {
            var stderr = _process.StandardError;
            var line = await stderr.ReadLineAsync();
            if (line != null)
            {
                _stderrException = new HomeProviderStderrException(line);
            }
        }, CancellationToken.None);

        var initMsg = new HomeInitMessage
        {
            SolarCapacityKw = solarCapacityKw,
            StartDate = startDate,
            EndDate = endDate,
            TimeZoneId = timeZoneId,
        };

        await SendMessageAsync(initMsg, ct);

        var response = await ReadLineWithTimeoutAsync(ct);
        var ack = JsonSerializer.Deserialize<HomeInitAckMessage>(response);

        if (ack?.Type != "initAck")
        {
            throw new InvalidOperationException($"Expected initAck from home provider, got: {response}");
        }
    }

    /// <summary>
    /// Request home consumption and solar generation for a timestamp.
    /// The home provider may request weather data before responding.
    /// </summary>
    public async Task<HomeResponseMessage> GetHomeDataAsync(
        DateTimeOffset timestamp, WeatherProviderResponseMessage weatherData, CancellationToken ct = default)
    {
        var request = new HomeRequestMessage { Timestamp = timestamp };
        await SendMessageAsync(request, ct);

        // Read responses — home provider may send a weatherRequest before its response
        while (true)
        {
            var response = await ReadLineWithTimeoutAsync(ct);
            var typed = JsonSerializer.Deserialize<TypedMessage>(response);
            if (typed == null)
                throw new InvalidOperationException($"Failed to parse home provider response: {response}");

            switch (typed.Type)
            {
                case "weatherRequest":
                    await SendWeatherAsync(weatherData, ct);
                    continue;

                case "homeResponse":
                    var homeResponse = JsonSerializer.Deserialize<HomeResponseMessage>(response,
                        new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase })
                        ?? throw new InvalidOperationException($"Failed to deserialize home response: {response}");
                    return homeResponse;

                default:
                    throw new InvalidOperationException($"Unexpected home provider message type: {typed.Type}");
            }
        }
    }

    private async Task SendWeatherAsync(WeatherProviderResponseMessage weatherData, CancellationToken ct)
    {
        // Forward the weather provider's response to the home provider
        var json = WeatherProviderSerializer.Serialize(weatherData);
        if (_stdin == null) throw new InvalidOperationException("Home provider not started");
        await _stdin.WriteLineAsync(json.AsMemory(), ct);
    }

    private async Task SendMessageAsync<T>(T message, CancellationToken ct)
    {
        if (_stdin == null) throw new InvalidOperationException("Home provider not started");
        string json = HomeProviderSerializer.Serialize(message);
        await _stdin.WriteLineAsync(json.AsMemory(), ct);
    }

    private async Task<string> ReadLineWithTimeoutAsync(CancellationToken ct)
    {
        if (_stdout == null) throw new InvalidOperationException("Home provider not started");

        ThrowIfStderrDetected();

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(_timeoutSeconds));

        try
        {
            var line = await _stdout.ReadLineAsync(cts.Token);
            ThrowIfStderrDetected();
            return line ?? throw new InvalidOperationException("Home provider closed stdout unexpectedly");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            ThrowIfStderrDetected();
            throw new TimeoutException($"Home provider did not respond within {_timeoutSeconds} seconds");
        }
    }

    private void ThrowIfStderrDetected()
    {
        if (_stderrException != null)
            throw _stderrException;
    }

    public async ValueTask DisposeAsync()
    {
        if (_stdin != null)
        {
            try { _stdin.Close(); } catch { }
        }

        if (_process != null && !_process.HasExited)
        {
            try
            {
                _process.Kill(entireProcessTree: true);
                await _process.WaitForExitAsync();
            }
            catch { }
        }

        _process?.Dispose();
    }
}

// For reading the "type" field to determine message kind
internal class TypedMessage
{
    [System.Text.Json.Serialization.JsonPropertyName("type")]
    public string Type { get; set; } = "";
}
