using System.Diagnostics;
using System.Text.Json;
using VppSim.Configuration;

namespace VppSim.Vpp;

public class VppReserveLimitViolationException : Exception
{
    public VppReserveLimitViolationException(double batteryPercent, double reservePercent, double requestedExportKw)
        : base($"VPP violated reserve limit! Battery at {batteryPercent:F1}% (reserve limit: {reservePercent:F1}%), " +
               $"but VPP requested export of {requestedExportKw:F2} kW. Simulation aborted.")
    {
    }
}

public class VppStderrException : Exception
{
    public VppStderrException(string stderrOutput)
        : base($"VPP wrote to stderr: {stderrOutput}")
    {
    }
}

public class VppProcessManager : IAsyncDisposable
{
    private readonly SimulationConfig _config;
    private Process? _process;
    private StreamWriter? _stdin;
    private StreamReader? _stdout;
    private Task? _stderrMonitor;
    private VppStderrException? _stderrException;

    public VppProcessManager(SimulationConfig config)
    {
        _config = config;
    }

    /// <summary>
    /// Start the VPP child process and perform the handshake.
    /// </summary>
    public async Task StartAndHandshakeAsync(DateTimeOffset startDate, DateTimeOffset endDate, string timeZoneId, CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo
        {
            FileName = _config.VppExecutablePath,
            Arguments = _config.VppArguments,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        _process = Process.Start(psi)
            ?? throw new InvalidOperationException($"Failed to start VPP process: {_config.VppExecutablePath}");

        _stdin = _process.StandardInput;
        _stdout = _process.StandardOutput;
        _stdin.AutoFlush = true;

        // Monitor stderr in the background — any output means the VPP has an error
        _stderrMonitor = Task.Run(async () =>
        {
            var stderr = _process.StandardError;
            var line = await stderr.ReadLineAsync();
            if (line != null)
            {
                _stderrException = new VppStderrException(line);
            }
        }, CancellationToken.None);

        // Send handshake
        var handshake = new HandshakeMessage
        {
            SolarCapacityKw = _config.SolarCapacityKw.Value,
            InverterCapacityKw = _config.InverterCapacityKw.Value,
            BatteryCapacityKwh = _config.BatteryCapacityKwh.Value,
            MaxChargeRateKw = _config.MaxChargeRateKw.Value,
            MaxDischargeRateKw = _config.MaxDischargeRateKw.Value,
            ReserveLimit = new ReserveLimitDto
            {
                Type = _config.ReserveLimit.Type == ReserveLimitType.Percent ? "percent" : "kwh",
                Value = _config.ReserveLimit.Value
            },
            StartDate = startDate,
            EndDate = endDate,
            TimeZoneId = timeZoneId,
        };

        await SendMessageAsync(handshake, ct);

        // Wait for acknowledgement
        var response = await ReadLineWithTimeoutAsync(ct);
        var ack = JsonSerializer.Deserialize<HandshakeAckMessage>(response);

        if (ack?.Type != "handshakeAck")
        {
            throw new InvalidOperationException($"Expected handshakeAck, got: {response}");
        }
    }

    /// <summary>
    /// Send an interval message and receive the VPP's decision.
    /// The VPP may request weather data before making its decision.
    /// Weather data is pre-fetched and passed in for forwarding.
    /// Validates the decision against the reserve limit.
    /// </summary>
    public async Task<DecisionMessage> SendIntervalAsync(
        IntervalMessage interval, WeatherResponseMessage weatherForVpp, CancellationToken ct = default)
    {
        await SendMessageAsync(interval, ct);

        // Read responses — VPP may send a weatherRequest before its decision
        while (true)
        {
            var response = await ReadLineWithTimeoutAsync(ct);

            // Peek at the type field to determine message kind
            var typed = JsonSerializer.Deserialize<TypedMessage>(response);
            if (typed == null)
                throw new InvalidOperationException($"Failed to parse VPP response: {response}");

            switch (typed.Type)
            {
                case "weatherRequest":
                    // VPP wants weather data — forward pre-fetched data
                    await SendMessageAsync(weatherForVpp, ct);
                    continue; // read next response

                case "decision":
                    var decision = JsonSerializer.Deserialize<DecisionMessage>(response)
                        ?? throw new InvalidOperationException($"Failed to deserialize decision: {response}");

                    // Validate reserve limit
                    if (decision.GridExchangeKw < 0) // export requested
                    {
                        double reservePercent = _config.ReserveLimit.Type == ReserveLimitType.Percent
                            ? _config.ReserveLimit.Value
                            : (_config.ReserveLimit.Value / _config.BatteryCapacityKwh.Value) * 100.0;

                        if (interval.House.BatteryChargePercent <= reservePercent)
                        {
                            throw new VppReserveLimitViolationException(
                                interval.House.BatteryChargePercent,
                                reservePercent,
                                decision.GridExchangeKw);
                        }
                    }

                    return decision;

                default:
                    throw new InvalidOperationException($"Unexpected VPP message type: {typed.Type}");
            }
        }
    }

    private async Task SendMessageAsync<T>(T message, CancellationToken ct)
    {
        if (_stdin == null) throw new InvalidOperationException("VPP process not started");

        string json = VppSerializer.Serialize(message);
        await _stdin.WriteLineAsync(json.AsMemory(), ct);
    }

    private async Task<string> ReadLineWithTimeoutAsync(CancellationToken ct)
    {
        if (_stdout == null) throw new InvalidOperationException("VPP process not started");

        // Check if VPP has written to stderr
        ThrowIfStderrDetected();

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(_config.VppTimeoutSeconds ?? 10));

        try
        {
            var line = await _stdout.ReadLineAsync(cts.Token);

            // Check again after read completes
            ThrowIfStderrDetected();

            return line ?? throw new InvalidOperationException("VPP process closed stdout unexpectedly");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            ThrowIfStderrDetected();
            throw new TimeoutException(
                $"VPP did not respond within {_config.VppTimeoutSeconds ?? 10} seconds");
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
