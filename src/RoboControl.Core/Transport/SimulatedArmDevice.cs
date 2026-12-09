using System.Diagnostics;
using RoboControl.Core.Models;
using RoboControl.Core.Protocol;

namespace RoboControl.Core.Transport;

/// <summary>
/// Built-in robotic arm simulator implementing the exact serial protocol for Demo mode
/// and deterministic automated testing without physical hardware.
/// </summary>
public sealed class SimulatedArmDevice : ISerialService
{
    public const string DemoPortName = "DEMO-ARM";

    private readonly object _stateLock = new();
    private readonly Random _rng;
    private readonly Stopwatch _uptime = new();
    private readonly double _degPerSecond;

    private IReadOnlyList<JointConfig> _joints;
    private readonly double[] _currentAngles = new double[4];
    private readonly double[] _targetAngles = new double[4];
    private int _streamIntervalMs;
    private long _lastTelemetryMs;
    private CancellationTokenSource? _simCts;
    private Task? _simTask;

    public SimulatedArmDevice(
        IReadOnlyList<JointConfig>? joints = null,
        double degPerSecond = 66.7,
        int? randomSeed = null)
    {
        _joints = joints ?? JointConfig.CreateDefaults();
        _degPerSecond = degPerSecond;
        _rng = randomSeed.HasValue ? new Random(randomSeed.Value) : new Random();
        ResetToHomeLocked();
    }

    public bool IsConnected { get; private set; }

    public string? PortName => IsConnected ? DemoPortName : null;

    public bool IsStopped { get; private set; }

    public int StreamIntervalMs
    {
        get { lock (_stateLock) return _streamIntervalMs; }
    }

    public double[] CurrentAngles
    {
        get { lock (_stateLock) return (double[])_currentAngles.Clone(); }
    }

    public double[] TargetAngles
    {
        get { lock (_stateLock) return (double[])_targetAngles.Clone(); }
    }

    public event Action<string>? LineReceived;

    public event Action<string>? Disconnected;

    public void UpdateJointLimits(IReadOnlyList<JointConfig> joints)
    {
        if (joints.Count != 4)
            throw new ArgumentException("Exactly 4 joint definitions are required.", nameof(joints));
        lock (_stateLock)
        {
            _joints = joints;
        }
    }

    public IReadOnlyList<string> GetAvailablePorts() => [DemoPortName];

    public Task ConnectAsync(string portName, int baudRate, CancellationToken cancellationToken = default)
    {
        lock (_stateLock)
        {
            if (IsConnected)
                throw new InvalidOperationException("Simulator is already connected.");
            ResetToHomeLocked();
            IsStopped = false;
            _streamIntervalMs = 0;
            _lastTelemetryMs = 0;
            _uptime.Restart();
            IsConnected = true;

            _simCts = new CancellationTokenSource();
            _simTask = Task.Run(() => SimulationLoopAsync(_simCts.Token));
        }

        EmitLine(ProtocolCodec.BuildReady());
        return Task.CompletedTask;
    }

    public async Task DisconnectAsync()
    {
        await ShutdownLoopAsync().ConfigureAwait(false);
        lock (_stateLock)
        {
            IsConnected = false;
            _uptime.Stop();
        }
    }

    /// <summary>
    /// Simulates an unexpected USB cable unplug for reliability testing.
    /// </summary>
    public async Task SimulateUnexpectedDisconnectAsync()
    {
        await ShutdownLoopAsync().ConfigureAwait(false);
        bool wasConnected;
        lock (_stateLock)
        {
            wasConnected = IsConnected;
            IsConnected = false;
            _uptime.Stop();
        }
        if (wasConnected)
            Disconnected?.Invoke("Simulated USB unplug.");
    }

    public Task SendLineAsync(string line, CancellationToken cancellationToken = default)
    {
        if (!IsConnected)
            throw new InvalidOperationException("Simulator is not connected.");

        string response = ProcessCommandLine(line);
        EmitLine(response);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Synchronously processes a single command line and returns the protocol reply.
    /// </summary>
    public string ProcessCommandLine(string line)
    {
        ArmCommand cmd = ProtocolCodec.ParseCommand(line);
        lock (_stateLock)
        {
            switch (cmd)
            {
                case PingCommand:
                    return ProtocolCodec.BuildOk();

                case StopCommand:
                    IsStopped = true;
                    Array.Copy(_currentAngles, _targetAngles, 4);
                    return ProtocolCodec.BuildOk();

                case ClearCommand:
                    IsStopped = false;
                    return ProtocolCodec.BuildOk();

                case StreamCommand stream:
                    _streamIntervalMs = stream.IntervalMs;
                    _lastTelemetryMs = _uptime.ElapsedMilliseconds;
                    return ProtocolCodec.BuildOk();

                case HomeCommand:
                    if (IsStopped)
                        return ProtocolCodec.BuildError(ProtocolErrorCodes.Stopped, "Emergency stop active");
                    for (int i = 0; i < 4; i++)
                        _targetAngles[i] = _joints[i].HomeAngle;
                    return ProtocolCodec.BuildOk();

                case MoveCommand move:
                    if (IsStopped)
                        return ProtocolCodec.BuildError(ProtocolErrorCodes.Stopped, "Emergency stop active");
                    if (!_joints[move.Joint].IsWithinLimits(move.Angle))
                    {
                        return ProtocolCodec.BuildError(
                            ProtocolErrorCodes.AngleOutsideLimits,
                            $"Angle {move.Angle} outside {_joints[move.Joint].MinAngle}..{_joints[move.Joint].MaxAngle}");
                    }
                    _targetAngles[move.Joint] = move.Angle;
                    return ProtocolCodec.BuildOk();

                case MoveAllCommand all:
                    if (IsStopped)
                        return ProtocolCodec.BuildError(ProtocolErrorCodes.Stopped, "Emergency stop active");
                    double[] candidate = [all.A0, all.A1, all.A2, all.A3];
                    for (int i = 0; i < 4; i++)
                    {
                        if (!_joints[i].IsWithinLimits(candidate[i]))
                        {
                            return ProtocolCodec.BuildError(
                                ProtocolErrorCodes.AngleOutsideLimits,
                                $"Joint {i} angle {candidate[i]} outside limits");
                        }
                    }
                    Array.Copy(candidate, _targetAngles, 4);
                    return ProtocolCodec.BuildOk();

                case InvalidCommand inv:
                    return ProtocolCodec.BuildError(inv.ErrorCode, inv.Reason);

                default:
                    return ProtocolCodec.BuildError(ProtocolErrorCodes.UnknownCommand, "Unknown command");
            }
        }
    }

    /// <summary>
    /// Advances simulated joint motion deterministically by dtSeconds (used by tests and background loop).
    /// </summary>
    public void StepMotion(double dtSeconds)
    {
        if (dtSeconds <= 0)
            return;

        lock (_stateLock)
        {
            if (IsStopped)
                return;

            double maxStep = _degPerSecond * dtSeconds;
            for (int i = 0; i < 4; i++)
            {
                double diff = _targetAngles[i] - _currentAngles[i];
                if (Math.Abs(diff) <= maxStep)
                    _currentAngles[i] = _targetAngles[i];
                else
                    _currentAngles[i] += Math.Sign(diff) * maxStep;
            }
        }
    }

    /// <summary>
    /// Builds a telemetry line from the current simulated state and small sensor noise.
    /// </summary>
    public string BuildCurrentTelemetryLine(long? elapsedMsOverride = null)
    {
        lock (_stateLock)
        {
            long elapsed = elapsedMsOverride ?? _uptime.ElapsedMilliseconds;
            bool moving = false;
            for (int i = 0; i < 4; i++)
            {
                if (Math.Abs(_targetAngles[i] - _currentAngles[i]) > 0.05)
                {
                    moving = true;
                    break;
                }
            }

            double tempBase = moving ? 29.5 : 26.2;
            double temp = Math.Round(tempBase + (_rng.NextDouble() - 0.5) * 0.6, 2);

            // Gripper closing (smaller angle) increases simulated contact pressure gently.
            double gripNorm = Math.Clamp((90.0 - _currentAngles[3]) / 80.0, 0.0, 1.0);
            double pressure = Math.Round(Math.Clamp(gripNorm * 65.0 + (_rng.NextDouble() - 0.5) * 2.5, 0.0, 100.0), 2);

            return ProtocolCodec.BuildTelemetry(
                elapsed,
                temp,
                pressure,
                _currentAngles[0],
                _currentAngles[1],
                _currentAngles[2],
                _currentAngles[3]);
        }
    }

    private async Task SimulationLoopAsync(CancellationToken ct)
    {
        const int tickMs = 20;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(tickMs, ct).ConfigureAwait(false);
                StepMotion(tickMs / 1000.0);

                string? telemetry = null;
                lock (_stateLock)
                {
                    if (_streamIntervalMs > 0 &&
                        _uptime.ElapsedMilliseconds - _lastTelemetryMs >= _streamIntervalMs)
                    {
                        _lastTelemetryMs = _uptime.ElapsedMilliseconds;
                        telemetry = BuildCurrentTelemetryLine(_lastTelemetryMs);
                    }
                }

                if (telemetry is not null)
                    EmitLine(telemetry);
            }
        }
        catch (OperationCanceledException)
        {
            // Clean stop.
        }
    }

    private async Task ShutdownLoopAsync()
    {
        var cts = Interlocked.Exchange(ref _simCts, null);
        if (cts is not null)
        {
            await cts.CancelAsync().ConfigureAwait(false);
            cts.Dispose();
        }

        var task = Interlocked.Exchange(ref _simTask, null);
        if (task is not null)
        {
            try
            {
                await task.ConfigureAwait(false);
            }
            catch
            {
                // Clean stop.
            }
        }
    }

    private void ResetToHomeLocked()
    {
        for (int i = 0; i < 4; i++)
        {
            _currentAngles[i] = _joints[i].HomeAngle;
            _targetAngles[i] = _joints[i].HomeAngle;
        }
    }

    private void EmitLine(string line) => LineReceived?.Invoke(line);

    public void Dispose()
    {
        DisconnectAsync().GetAwaiter().GetResult();
    }
}
