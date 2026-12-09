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
    private readonly IFileDialogService _dialogs;
    private readonly SettingsService _settingsService;
    private readonly JogRateLimiter _jogLimiter;
    private readonly TelemetryStore _telemetryStore;
    private readonly SequencePlayer _sequencePlayer;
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
    private bool _showReconnect;

    [ObservableProperty]
    private double _selectedStepSize = 5.0;

    [ObservableProperty]
    private string _controlValidationMessage = string.Empty;

    [ObservableProperty]
    private int _newStepDelayMs = 500;

    [ObservableProperty]
    private int _selectedSequenceIndex = -1;

    [ObservableProperty]
    private bool _loopSequence;

    [ObservableProperty]
    private string _sequenceStatusText = "Sequence: Idle";

    [ObservableProperty]
    private double _windowWidth = 1360;

    [ObservableProperty]
    private double _windowHeight = 860;

    [ObservableProperty]
    private string _settingsStatusText = string.Empty;

    public bool CanMove => IsConnected && !IsStopped;

    public ObservableCollection<int> BaudRates { get; } = [9600, 57600, 115200];

    public ObservableCollection<double> StepSizes { get; } = [1.0, 5.0, 10.0];

    public ObservableCollection<JointControlViewModel> Joints { get; } = new();

    public ObservableCollection<SequenceStep> SequenceSteps { get; } = new();

    public ObservableCollection<CommandLogEntry> CommandLog { get; } = new();

    public TelemetryChartsViewModel Charts { get; }

    public TelemetryStore TelemetryStore => _telemetryStore;

    public string DisclaimerText => "Learning project — not for safety-critical or clinical use";

    public MainViewModel(
        ArmController? controller = null,
        IUiDispatcher? dispatcher = null,
        ITimeProvider? timeProvider = null,
        IFileDialogService? fileDialogs = null,
        SettingsService? settingsService = null,
        bool enableChartTimer = true)
    {
        _controller = controller ?? new ArmController(timeProvider: timeProvider);
        _dispatcher = dispatcher ?? new WpfUiDispatcher();
        _dialogs = fileDialogs ?? new WpfFileDialogService();
        _settingsService = settingsService ?? new SettingsService();
        _jogLimiter = new JogRateLimiter(timeProvider, minIntervalMs: 50);
        _telemetryStore = new TelemetryStore(timeProvider: timeProvider);
        _sequencePlayer = new SequencePlayer(_controller, timeProvider);
        Charts = new TelemetryChartsViewModel(timeProvider);

        AppSettings loaded = _settingsService.Load();
        if (_settingsService.LastCorruptBackupPath is not null)
        {
            SettingsStatusText = "Corrupt settings backed up; loaded defaults.";
        }

        _isDemoMode = loaded.DemoMode;
        _selectedBaudRate = loaded.BaudRate;
        _selectedStepSize = loaded.StepSize;
        _windowWidth = loaded.WindowWidth > 400 ? loaded.WindowWidth : 1360;
        _windowHeight = loaded.WindowHeight > 300 ? loaded.WindowHeight : 860;

        foreach (JointConfig cfg in loaded.JointLimits)
            Joints.Add(new JointControlViewModel(cfg));
        _controller.Simulator.UpdateJointLimits(loaded.JointLimits);

        _controller.LogAdded += OnControllerLogAdded;
        _controller.ConnectionChanged += OnControllerConnectionChanged;
        _controller.StoppedChanged += OnControllerStoppedChanged;
        _controller.TelemetryReceived += OnControllerTelemetryReceived;
        _sequencePlayer.StateChanged += OnSequenceStateChanged;
        _sequencePlayer.StepIndexChanged += OnSequenceStepChanged;

        if (enableChartTimer)
        {
            _chartRefreshTimer = new System.Timers.Timer(100);
            _chartRefreshTimer.AutoReset = true;
            _chartRefreshTimer.Elapsed += (_, _) => _dispatcher.Invoke(() => Charts.FlushPendingSamples());
            _chartRefreshTimer.Start();
        }

        RefreshPorts();
        if (!string.IsNullOrWhiteSpace(loaded.LastPort) && AvailablePorts.Contains(loaded.LastPort))
            SelectedPort = loaded.LastPort;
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
            ShowReconnect = false;
            await _controller.ConnectAsync(port, SelectedBaudRate, IsDemoMode, streamIntervalMs: 100);
        }
        catch (Exception ex)
        {
            ConnectionStatusText = $"Error: {ex.Message}";
        }
    }

    [RelayCommand]
    private Task ReconnectAsync() => ToggleConnectionAsync();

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

    [RelayCommand]
    private async Task ExportLogAsync()
    {
        if (CommandLog.Count == 0)
        {
            _dialogs.ShowWarning("Save Command Log", "Command log is empty.");
            return;
        }
        string? path = _dialogs.PickSaveFile("Save Command Log", "Text Files (*.txt)|*.txt", "robocontrol-log.txt");
        if (path is null)
            return;
        try
        {
            await ExportService.ExportCommandLogAsync(path, CommandLog.ToArray());
        }
        catch (Exception ex)
        {
            _dialogs.ShowWarning("Save Log Failed", ex.Message);
        }
    }

    [RelayCommand]
    private async Task ExportTelemetryCsvAsync()
    {
        var snapshot = _telemetryStore.GetSnapshot();
        if (snapshot.Count == 0)
        {
            _dialogs.ShowWarning("Export Telemetry CSV", "No telemetry data recorded yet.");
            return;
        }
        string? path = _dialogs.PickSaveFile("Export Telemetry CSV", "CSV Files (*.csv)|*.csv", "telemetry.csv");
        if (path is null)
            return;
        try
        {
            await ExportService.ExportTelemetryCsvAsync(path, snapshot);
        }
        catch (Exception ex)
        {
            _dialogs.ShowWarning("CSV Export Failed", ex.Message);
        }
    }

    [RelayCommand]
    private void SaveSettings()
    {
        foreach (var joint in Joints)
        {
            if (!joint.TryApplyEditedLimits(out string error))
            {
                SettingsStatusText = error;
                return;
            }
        }
        PersistSettingsSnapshot();
        SettingsStatusText = "Settings saved.";
    }

    private void PersistSettingsSnapshot()
    {
        var configs = Joints.Select(j => j.Config).ToList();
        _controller.Simulator.UpdateJointLimits(configs);
        var settings = new AppSettings
        {
            LastPort = SelectedPort,
            BaudRate = SelectedBaudRate,
            DemoMode = IsDemoMode,
            StepSize = SelectedStepSize,
            WindowWidth = WindowWidth,
            WindowHeight = WindowHeight,
            JointLimits = configs,
        };
        _settingsService.Save(settings);
    }

    [RelayCommand]
    private void RestoreDefaultLimits()
    {
        var defaults = JointConfig.CreateDefaults();
        for (int i = 0; i < 4; i++)
            Joints[i].UpdateConfig(defaults[i]);
        _controller.Simulator.UpdateJointLimits(defaults);
        SettingsStatusText = "Restored default joint limits.";
    }

    [RelayCommand]
    private void RecordSequenceStep()
    {
        double[] angles = Joints.Select(j => j.TryParseTargetAngle(out double a) ? a : j.CurrentAngle).ToArray();
        int delay = Math.Max(0, NewStepDelayMs);
        SequenceSteps.Add(new SequenceStep(angles[0], angles[1], angles[2], angles[3], delay));
        SelectedSequenceIndex = SequenceSteps.Count - 1;
    }

    [RelayCommand]
    private void DeleteSequenceStep()
    {
        if (SelectedSequenceIndex < 0 || SelectedSequenceIndex >= SequenceSteps.Count)
            return;
        int idx = SelectedSequenceIndex;
        SequenceSteps.RemoveAt(idx);
        SelectedSequenceIndex = Math.Min(idx, SequenceSteps.Count - 1);
    }

    [RelayCommand]
    private void MoveSequenceStepUp()
    {
        int idx = SelectedSequenceIndex;
        if (idx <= 0 || idx >= SequenceSteps.Count)
            return;
        SequenceSteps.Move(idx, idx - 1);
        SelectedSequenceIndex = idx - 1;
    }

    [RelayCommand]
    private void MoveSequenceStepDown()
    {
        int idx = SelectedSequenceIndex;
        if (idx < 0 || idx >= SequenceSteps.Count - 1)
            return;
        SequenceSteps.Move(idx, idx + 1);
        SelectedSequenceIndex = idx + 1;
    }

    [RelayCommand]
    private void PlaySequence()
    {
        try
        {
            _sequencePlayer.Start(
                SequenceSteps.ToArray(),
                Joints.Select(j => j.Config).ToArray(),
                LoopSequence);
        }
        catch (Exception ex)
        {
            SequenceStatusText = $"Sequence: {ex.Message}";
        }
    }

    [RelayCommand]
    private void PauseSequence() => _sequencePlayer.Pause();

    [RelayCommand]
    private void StopSequence() => _sequencePlayer.Stop();

    [RelayCommand]
    private async Task SaveSequenceAsync()
    {
        if (SequenceSteps.Count == 0)
        {
            _dialogs.ShowWarning("Save Sequence", "Record at least one step before saving.");
            return;
        }
        string? path = _dialogs.PickSaveFile("Save Sequence", "JSON Files (*.json)|*.json", "sequence.json");
        if (path is null)
            return;

        try
        {
            var seq = new ArmSequence { Steps = SequenceSteps.ToList() };
            await SequenceStore.SaveAsync(path, seq);
            SequenceStatusText = $"Saved {SequenceSteps.Count} step(s)";
        }
        catch (Exception ex)
        {
            _dialogs.ShowWarning("Save Failed", ex.Message);
        }
    }

    [RelayCommand]
    private async Task LoadSequenceAsync()
    {
        string? path = _dialogs.PickOpenFile("Load Sequence", "JSON Files (*.json)|*.json");
        if (path is null)
            return;

        try
        {
            var seq = await SequenceStore.LoadAsync(path);
            SequenceSteps.Clear();
            foreach (var step in seq.Steps)
                SequenceSteps.Add(step);
            SequenceStatusText = $"Loaded {SequenceSteps.Count} step(s)";
        }
        catch (Exception ex)
        {
            _dialogs.ShowWarning("Load Failed", ex.Message);
        }
    }

    private void OnSequenceStateChanged(SequencePlaybackState state)
    {
        _dispatcher.Invoke(() => SequenceStatusText = $"Sequence: {state}");
    }

    private void OnSequenceStepChanged(int idx)
    {
        if (idx < 0)
            return;
        _dispatcher.Invoke(() =>
            SequenceStatusText = $"Sequence: Playing step {idx + 1}/{SequenceSteps.Count}");
    }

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
            if (connected)
            {
                ShowReconnect = false;
            }
            else if (!string.Equals(status, "Disconnected", StringComparison.Ordinal))
            {
                ShowReconnect = true;
            }
            else
            {
                ShowReconnect = false;
            }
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
        try
        {
            PersistSettingsSnapshot();
        }
        catch
        {
            // Ignore shutdown settings write failures.
        }
        _chartRefreshTimer?.Stop();
        _chartRefreshTimer?.Dispose();
        _sequencePlayer.StateChanged -= OnSequenceStateChanged;
        _sequencePlayer.StepIndexChanged -= OnSequenceStepChanged;
        _sequencePlayer.Dispose();
        _controller.LogAdded -= OnControllerLogAdded;
        _controller.ConnectionChanged -= OnControllerConnectionChanged;
        _controller.StoppedChanged -= OnControllerStoppedChanged;
        _controller.TelemetryReceived -= OnControllerTelemetryReceived;
        _controller.Dispose();
    }
}
