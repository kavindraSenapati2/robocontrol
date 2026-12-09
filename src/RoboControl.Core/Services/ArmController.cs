using System.Collections.Concurrent;
using RoboControl.Core.Models;
using RoboControl.Core.Protocol;
using RoboControl.Core.Transport;

namespace RoboControl.Core.Services;

/// <summary>
/// Coordinates serial/simulator connections, command ACK timeouts, E-stop priority,
/// and incoming telemetry/log routing without any WPF dependency.
/// </summary>
public sealed class ArmController : IDisposable
{
    private readonly Func<ISerialService> _realFactory;
    private readonly SimulatedArmDevice _simulator;
    private readonly ITimeProvider _time;
    private readonly SemaphoreSlim _txLock = new(1, 1);
    private readonly ConcurrentQueue<TaskCompletionSource<ArmResponse>> _pendingAcks = new();

    private ISerialService? _activeTransport;
    private bool _disconnectingIntentionally;
    private int _disposed;

    public ArmController(
        Func<ISerialService>? realFactory = null,
        SimulatedArmDevice? simulator = null,
        ITimeProvider? timeProvider = null)
    {
        _realFactory = realFactory ?? (() => new SerialPortService());
        _simulator = simulator ?? new SimulatedArmDevice();
        _time = timeProvider ?? SystemTimeProvider.Instance;
    }

    public bool IsConnected => _activeTransport is { IsConnected: true };

    public bool IsDemoMode { get; private set; }

    public bool IsStopped { get; private set; }

    public int CommandAckTimeoutMs { get; set; } = 500;

    public int MalformedLineCount { get; private set; }

    public SimulatedArmDevice Simulator => _simulator;

    public event Action<CommandLogEntry>? LogAdded;

    public event Action<TelemetryResponse>? TelemetryReceived;

    public event Action<bool, string>? ConnectionChanged;

    public event Action<bool>? StoppedChanged;

    public IReadOnlyList<string> GetAvailablePorts(bool demoMode) =>
        demoMode ? _simulator.GetAvailablePorts() : _realFactory().GetAvailablePorts();

    public async Task ConnectAsync(
        string portName,
        int baudRate,
        bool demoMode,
        int streamIntervalMs = 100,
        CancellationToken cancellationToken = default)
    {
        if (IsConnected)
            await DisconnectAsync().ConfigureAwait(false);

        IsDemoMode = demoMode;
        IsStopped = false;
        _disconnectingIntentionally = false;

        ISerialService transport = demoMode ? _simulator : _realFactory();
        transport.LineReceived += OnTransportLineReceived;
        transport.Disconnected += OnTransportDisconnected;

        try
        {
            await transport.ConnectAsync(portName, baudRate, cancellationToken).ConfigureAwait(false);
            _activeTransport = transport;
            AddLog("INFO", $"Connected to {(demoMode ? "Demo simulator" : portName)} @ {baudRate} baud");
            ConnectionChanged?.Invoke(true, demoMode ? "Connected (Demo)" : $"Connected ({portName})");
            StoppedChanged?.Invoke(false);

            // Send initial PING and start telemetry stream.
            await SendCommandAsync(ProtocolCodec.BuildPing(), cancellationToken).ConfigureAwait(false);
            if (streamIntervalMs > 0)
                await SendCommandAsync(ProtocolCodec.BuildStream(streamIntervalMs), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            transport.LineReceived -= OnTransportLineReceived;
            transport.Disconnected -= OnTransportDisconnected;
            if (!demoMode)
                transport.Dispose();
            _activeTransport = null;
            AddLog("WARN", $"Connection failed: {ex.Message}");
            ConnectionChanged?.Invoke(false, $"Disconnected ({ex.Message})");
            throw;
        }
    }

    public async Task DisconnectAsync()
    {
        var transport = Interlocked.Exchange(ref _activeTransport, null);
        if (transport is null)
            return;

        _disconnectingIntentionally = true;
        CancelAllPendingAcks();
        try
        {
            if (transport.IsConnected)
                await transport.DisconnectAsync().ConfigureAwait(false);
        }
        finally
        {
            transport.LineReceived -= OnTransportLineReceived;
            transport.Disconnected -= OnTransportDisconnected;
            if (!ReferenceEquals(transport, _simulator))
                transport.Dispose();
            IsStopped = false;
            AddLog("INFO", "Disconnected");
            ConnectionChanged?.Invoke(false, "Disconnected");
            StoppedChanged?.Invoke(false);
        }
    }

    public async Task<ArmResponse?> SendCommandAsync(
        string commandLine,
        CancellationToken cancellationToken = default)
    {
        var transport = _activeTransport;
        if (transport is null || !transport.IsConnected)
            throw new InvalidOperationException("Not connected to robotic arm.");

        await _txLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await SendAndAwaitAckInternalAsync(transport, commandLine, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _txLock.Release();
        }
    }

    /// <summary>
    /// Sends STOP immediately without waiting behind queued normal commands.
    /// </summary>
    public async Task EmergencyStopAsync()
    {
        var transport = _activeTransport;
        if (transport is null || !transport.IsConnected)
            return;

        IsStopped = true;
        StoppedChanged?.Invoke(true);
        CancelAllPendingAcks();

        string cmd = ProtocolCodec.BuildStop();
        AddLog("TX", cmd);
        try
        {
            await transport.SendLineAsync(cmd).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            AddLog("WARN", $"E-Stop send warning: {ex.Message}");
        }
    }

    public async Task ClearStopAsync(CancellationToken cancellationToken = default)
    {
        var reply = await SendCommandAsync(ProtocolCodec.BuildClear(), cancellationToken)
            .ConfigureAwait(false);
        if (reply is OkResponse)
        {
            IsStopped = false;
            StoppedChanged?.Invoke(false);
        }
    }

    private async Task<ArmResponse?> SendAndAwaitAckInternalAsync(
        ISerialService transport,
        string commandLine,
        CancellationToken cancellationToken)
    {
        var tcs = new TaskCompletionSource<ArmResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingAcks.Enqueue(tcs);

        AddLog("TX", commandLine);
        try
        {
            await transport.SendLineAsync(commandLine, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            TryDrainSpecificAck(tcs);
            AddLog("WARN", $"Send failed: {ex.Message}");
            return null;
        }

        if (tcs.Task.IsCompleted)
            return await tcs.Task.ConfigureAwait(false);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var delayTask = _time.DelayAsync(TimeSpan.FromMilliseconds(CommandAckTimeoutMs), timeoutCts.Token);
        var completed = await Task.WhenAny(tcs.Task, delayTask).ConfigureAwait(false);

        if (completed == tcs.Task)
        {
            await timeoutCts.CancelAsync().ConfigureAwait(false);
            return await tcs.Task.ConfigureAwait(false);
        }

        TryDrainSpecificAck(tcs);
        if (!cancellationToken.IsCancellationRequested)
            AddLog("WARN", $"timeout waiting for reply to '{commandLine}' ({CommandAckTimeoutMs} ms)");
        return null;
    }

    private void OnTransportLineReceived(string rawLine)
    {
        ArmResponse parsed = ProtocolCodec.ParseResponse(rawLine);

        switch (parsed)
        {
            case TelemetryResponse tel:
                TelemetryReceived?.Invoke(tel);
                return;

            case InvalidLineResponse invalid:
                MalformedLineCount++;
                AddLog("WARN", $"Malformed line ignored: '{invalid.RawLine}' ({invalid.Reason})");
                return;

            case ReadyResponse:
                AddLog("RX", rawLine);
                return;

            case OkResponse:
                AddLog("RX", rawLine);
                ResolveNextAck(parsed);
                return;

            case ErrorResponse err:
                AddLog("RX", rawLine);
                if (err.Code == ProtocolErrorCodes.Stopped)
                {
                    IsStopped = true;
                    StoppedChanged?.Invoke(true);
                }
                ResolveNextAck(parsed);
                return;
        }
    }

    private void OnTransportDisconnected(string reason)
    {
        if (_disconnectingIntentionally)
            return;

        var transport = Interlocked.Exchange(ref _activeTransport, null);
        if (transport is not null)
        {
            transport.LineReceived -= OnTransportLineReceived;
            transport.Disconnected -= OnTransportDisconnected;
            if (!ReferenceEquals(transport, _simulator))
                transport.Dispose();
        }

        CancelAllPendingAcks();
        IsStopped = false;
        AddLog("WARN", $"Connection lost: {reason}");
        ConnectionChanged?.Invoke(false, $"Disconnected ({reason})");
        StoppedChanged?.Invoke(false);
    }

    private void ResolveNextAck(ArmResponse response)
    {
        while (_pendingAcks.TryDequeue(out var tcs))
        {
            if (tcs.TrySetResult(response))
                break;
        }
    }

    private void TryDrainSpecificAck(TaskCompletionSource<ArmResponse> target)
    {
        target.TrySetCanceled();
    }

    private void CancelAllPendingAcks()
    {
        while (_pendingAcks.TryDequeue(out var tcs))
            tcs.TrySetCanceled();
    }

    private void AddLog(string direction, string text) =>
        LogAdded?.Invoke(new CommandLogEntry(_time.UtcNow, direction, text));

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;
        DisconnectAsync().GetAwaiter().GetResult();
        _simulator.Dispose();
        _txLock.Dispose();
    }
}
