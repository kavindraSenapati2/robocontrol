using System.Collections.ObjectModel;
using RoboControl.App.Services;
using RoboControl.Core.Models;
using RoboControl.Core.Protocol;
using RoboControl.Core.Services;

namespace RoboControl.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private const int MaxLogEntries = 2000;

    private readonly ArmController _controller;
    private readonly IUiDispatcher _dispatcher;
    private readonly JogRateLimiter _jogLimiter;
    private readonly TelemetryStore _telemetryStore;
    private readonly System.Timers.Timer? _chartRefreshTimer;

    [ObservableProperty]
    private ObservableCollection<string> _availablePorts = new();

    [ObservableProperty]
    private string? _selectedPort;

    [ObservableProperty]
    private int _selectedBaudRate = 115200;

    [ObservableProperty]
    private bool _isDemoMode = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanMove))]
    private bool _isConnected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanMove))]
    private bool _isStopped;

    [ObservableProperty]
    private string _connectionStatusText = "Disconnected";

    [ObservableProperty]
    private bool _autoScrollLog = true;

    [ObservableProperty]
    private string _connectButtonText = "Connect";

    [ObservableProperty]
    private double _selectedStepSize = 5.0;

    [ObservableProperty]
    private string _controlValidationMessage = string.Empty;

    public bool CanMove => IsConnected && !IsStopped;

    public ObservableCollection<int> BaudRates { get; } = [9600, 57600, 115200];

    public ObservableCollection<double> StepSizes { get; } = [1.0, 5.0, 10.0];

    public ObservableCollection<JointControlViewModel> Joints { get; } = new();

    public ObservableCollection<CommandLogEntry> CommandLog { get; } = new();

    public TelemetryChartsViewModel Charts { get; }

    public TelemetryStore TelemetryStore => _telemetryStore;

    public string DisclaimerText => "Learning project — not for safety-critical or clinical use";

    public MainViewModel(
        ArmController? controller = null,
        IUiDispatcher? dispatcher = null,
        ITimeProvider? timeProvider = null,
        bool enableChartTimer = true)
    {
        _controller = controller ?? new ArmController(timeProvider: timeProvider);
        _dispatcher = dispatcher ?? new WpfUiDispatcher();
        _jogLimiter = new JogRateLimiter(timeProvider, minIntervalMs: 50);
        _telemetryStore = new TelemetryStore(timeProvider: timeProvider);
        Charts = new TelemetryChartsViewModel(timeProvider);

        foreach (JointConfig cfg in JointConfig.CreateDefaults())
            Joints.Add(new JointControlViewModel(cfg));

        _controller.LogAdded += OnControllerLogAdded;
        _controller.ConnectionChanged += OnControllerConnectionChanged;
        _controller.StoppedChanged += OnControllerStoppedChanged;
        _controller.TelemetryReceived += OnControllerTelemetryReceived;

        if (enableChartTimer)
        {
            _chartRefreshTimer = new System.Timers.Timer(100);
            _chartRefreshTimer.AutoReset = true;
            _chartRefreshTimer.Elapsed += (_, _) => _dispatcher.Invoke(() => Charts.FlushPendingSamples());
            _chartRefreshTimer.Start();
        }

        RefreshPorts();
    }

    partial void OnIsDemoModeChanged(bool value) => RefreshPorts();

    [RelayCommand]
    private void RefreshPorts()
    {
        IReadOnlyList<string> ports = _controller.GetAvailablePorts(IsDemoMode);
        AvailablePorts.Clear();
        foreach (string p in ports)
            AvailablePorts.Add(p);

        if (AvailablePorts.Count > 0 && (SelectedPort is null || !AvailablePorts.Contains(SelectedPort)))
            SelectedPort = AvailablePorts[0];
    }

    [RelayCommand]
    private async Task ToggleConnectionAsync()
    {
        if (IsConnected)
        {
            await _controller.DisconnectAsync();
            return;
        }

        string port = SelectedPort ?? (IsDemoMode ? "DEMO-ARM" : string.Empty);
        if (string.IsNullOrWhiteSpace(port))
        {
            ConnectionStatusText = "Select a COM port first";
            return;
        }

        try
        {
            ControlValidationMessage = string.Empty;
            await _controller.ConnectAsync(port, SelectedBaudRate, IsDemoMode, streamIntervalMs: 100);
        }
        catch (Exception ex)
        {
            ConnectionStatusText = $"Error: {ex.Message}";
        }
    }

    [RelayCommand]
    private Task JogMinusAsync(JointControlViewModel? joint) => JogInternalAsync(joint, -SelectedStepSize);

    [RelayCommand]
    private Task JogPlusAsync(JointControlViewModel? joint) => JogInternalAsync(joint, +SelectedStepSize);

    private async Task JogInternalAsync(JointControlViewModel? joint, double delta)
    {
        if (joint is null || !CanMove)
            return;
        if (!_jogLimiter.TryAcquire())
            return;

        double baseAngle = joint.TryParseTargetAngle(out double parsed) ? parsed : joint.CurrentAngle;
        double requested = baseAngle + delta;
        double clamped = joint.Config.Clamp(requested);

        ControlValidationMessage = !joint.Config.IsWithinLimits(requested)
            ? $"{joint.Name} clamped to limit [{joint.Config.MinAngle:0.#}°, {joint.Config.MaxAngle:0.#}°]."
            : string.Empty;

        joint.SetTargetAngle(clamped);
        if (IsDemoMode && !IsConnected)
            return;
        await _controller.SendCommandAsync(ProtocolCodec.BuildMove(joint.Id, clamped));
    }

    [RelayCommand]
    private async Task SendPoseAsync()
    {
        if (!CanMove)
            return;

        double[] requested = new double[4];
        for (int i = 0; i < 4; i++)
        {
            if (!Joints[i].TryParseTargetAngle(out double angle))
            {
                ControlValidationMessage = $"Invalid number in {Joints[i].Name} angle box.";
                return;
            }
            requested[i] = angle;
        }

        IReadOnlyList<JointConfig> configs = Joints.Select(j => j.Config).ToArray();
        var (clamped, warnings) = PoseValidator.ValidateAndClamp(configs, requested);
        ControlValidationMessage = warnings.Count > 0 ? string.Join(" ", warnings) : string.Empty;

        for (int i = 0; i < 4; i++)
            Joints[i].SetTargetAngle(clamped[i]);

        await _controller.SendCommandAsync(
            ProtocolCodec.BuildMoveAll(clamped[0], clamped[1], clamped[2], clamped[3]));
    }

    [RelayCommand]
    private async Task HomeAsync()
    {
        if (!CanMove)
            return;
        ControlValidationMessage = string.Empty;
        foreach (var joint in Joints)
            joint.SetTargetAngle(joint.Config.HomeAngle);
        await _controller.SendCommandAsync(ProtocolCodec.BuildHome());
    }

    [RelayCommand]
    private async Task EmergencyStopAsync()
    {
        ControlValidationMessage = "Emergency Stop activated — clear stop before moving.";
        await _controller.EmergencyStopAsync();
    }

    [RelayCommand]
    private async Task ClearStopAsync()
    {
        if (!IsConnected)
            return;
        ControlValidationMessage = string.Empty;
        await _controller.ClearStopAsync();
    }

    [RelayCommand]
    private void ClearLog() => CommandLog.Clear();

    private void OnControllerLogAdded(CommandLogEntry entry)
    {
        _dispatcher.Invoke(() =>
        {
            CommandLog.Add(entry);
            while (CommandLog.Count > MaxLogEntries)
                CommandLog.RemoveAt(0);
        });
    }

    private void OnControllerConnectionChanged(bool connected, string status)
    {
        _dispatcher.Invoke(() =>
        {
            IsConnected = connected;
            ConnectButtonText = connected ? "Disconnect" : "Connect";
            ConnectionStatusText = status;
        });
    }

    private void OnControllerStoppedChanged(bool stopped)
    {
        _dispatcher.Invoke(() => IsStopped = stopped);
    }

    private void OnControllerTelemetryReceived(TelemetryResponse tel)
    {
        TelemetrySample sample = _telemetryStore.Add(tel);
        Charts.EnqueueSample(sample);

        _dispatcher.Invoke(() =>
        {
            Joints[0].CurrentAngle = tel.Joint0Deg;
            Joints[1].CurrentAngle = tel.Joint1Deg;
            Joints[2].CurrentAngle = tel.Joint2Deg;
            Joints[3].CurrentAngle = tel.Joint3Deg;
            if (_chartRefreshTimer is null)
                Charts.FlushPendingSamples(force: true);
        });
    }

    public void Dispose()
    {
        _chartRefreshTimer?.Stop();
        _chartRefreshTimer?.Dispose();
        _controller.LogAdded -= OnControllerLogAdded;
        _controller.ConnectionChanged -= OnControllerConnectionChanged;
        _controller.StoppedChanged -= OnControllerStoppedChanged;
        _controller.TelemetryReceived -= OnControllerTelemetryReceived;
        _controller.Dispose();
    }
}
