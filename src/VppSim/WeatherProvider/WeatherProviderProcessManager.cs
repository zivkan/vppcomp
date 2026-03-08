using System.Diagnostics;
using System.Text.Json;

namespace VppSim.WeatherProvider;

public class WeatherProviderStderrException : Exception
{
    public WeatherProviderStderrException(string stderrOutput)
        : base($"Weather provider wrote to stderr: {stderrOutput}")
    {
    }
}

public class WeatherProviderProcessManager : IAsyncDisposable
{
    private readonly string _executablePath;
    private readonly string _arguments;
    private readonly int _timeoutSeconds;
    private Process? _process;
    private StreamWriter? _stdin;
    private StreamReader? _stdout;
    private Task? _stderrMonitor;
    private WeatherProviderStderrException? _stderrException;

    public WeatherProviderProcessManager(string executablePath, string arguments = "", int timeoutSeconds = 30)
    {
        _executablePath = executablePath;
        _arguments = arguments;
        _timeoutSeconds = timeoutSeconds;
    }

    public async Task StartAndInitAsync(DateTimeOffset startDate, DateTimeOffset endDate,
        string timeZoneId, CancellationToken ct = default)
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
            ?? throw new InvalidOperationException($"Failed to start weather provider: {_executablePath}");

        _stdin = _process.StandardInput;
        _stdout = _process.StandardOutput;
        _stdin.AutoFlush = true;

        _stderrMonitor = Task.Run(async () =>
        {
            var stderr = _process.StandardError;
            var line = await stderr.ReadLineAsync();
            if (line != null)
            {
                _stderrException = new WeatherProviderStderrException(line);
            }
        }, CancellationToken.None);

        var initMsg = new WeatherInitMessage
        {
            StartDate = startDate,
            EndDate = endDate,
            TimeZoneId = timeZoneId,
        };

        await SendMessageAsync(initMsg, ct);

        var response = await ReadLineWithTimeoutAsync(ct);
        var ack = JsonSerializer.Deserialize<WeatherInitAckMessage>(response);

        if (ack?.Type != "initAck")
        {
            throw new InvalidOperationException($"Expected initAck from weather provider, got: {response}");
        }
    }

    public async Task<WeatherProviderResponseMessage> GetWeatherAsync(DateTimeOffset timestamp, CancellationToken ct = default)
    {
        var request = new WeatherProviderRequestMessage { Timestamp = timestamp };
        await SendMessageAsync(request, ct);

        var response = await ReadLineWithTimeoutAsync(ct);
        var weatherResponse = JsonSerializer.Deserialize<WeatherProviderResponseMessage>(response,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase })
            ?? throw new InvalidOperationException($"Failed to deserialize weather response: {response}");

        if (weatherResponse.Type != "weatherResponse")
        {
            throw new InvalidOperationException($"Expected weatherResponse, got: {weatherResponse.Type}");
        }

        return weatherResponse;
    }

    private async Task SendMessageAsync<T>(T message, CancellationToken ct)
    {
        if (_stdin == null) throw new InvalidOperationException("Weather provider not started");
        string json = WeatherProviderSerializer.Serialize(message);
        await _stdin.WriteLineAsync(json.AsMemory(), ct);
    }

    private async Task<string> ReadLineWithTimeoutAsync(CancellationToken ct)
    {
        if (_stdout == null) throw new InvalidOperationException("Weather provider not started");

        ThrowIfStderrDetected();

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(_timeoutSeconds));

        try
        {
            var line = await _stdout.ReadLineAsync(cts.Token);
            ThrowIfStderrDetected();
            return line ?? throw new InvalidOperationException("Weather provider closed stdout unexpectedly");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            ThrowIfStderrDetected();
            throw new TimeoutException($"Weather provider did not respond within {_timeoutSeconds} seconds");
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
