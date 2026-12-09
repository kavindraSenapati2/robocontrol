using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RoboControl.App.Services;
using RoboControl.Core.Models;
using RoboControl.Core.Protocol;
using RoboControl.Core.Services;

namespace RoboControl.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private const int MaxLogEntries = 2000;

    private readonly ArmController _controller;
    private readonly IUiDispatcher _dispatcher;

    [ObservableProperty]
    private ObservableCollection<string> _availablePorts = new();

    [ObservableProperty]
    private string? _selectedPort;

    [ObservableProperty]
    private int _selectedBaudRate = 115200;

    [ObservableProperty]
    private bool _isDemoMode = true;

    [ObservableProperty]
    private bool _isConnected;

    [ObservableProperty]
    private bool _isStopped;

    [ObservableProperty]
    private string _connectionStatusText = "Disconnected";

    [ObservableProperty]
    private bool _autoScrollLog = true;

    [ObservableProperty]
    private string _connectButtonText = "Connect";

    public ObservableCollection<int> BaudRates { get; } = [9600, 57600, 115200];

    public ObservableCollection<CommandLogEntry> CommandLog { get; } = new();

    public string DisclaimerText => "Learning project — not for safety-critical or clinical use";

    public MainViewModel(ArmController? controller = null, IUiDispatcher? dispatcher = null)
    {
        _controller = controller ?? new ArmController();
        _dispatcher = dispatcher ?? new WpfUiDispatcher();

        _controller.LogAdded += OnControllerLogAdded;
        _controller.ConnectionChanged += OnControllerConnectionChanged;
        _controller.StoppedChanged += OnControllerStoppedChanged;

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
            await _controller.ConnectAsync(port, SelectedBaudRate, IsDemoMode, streamIntervalMs: 100);
        }
        catch (Exception ex)
        {
            ConnectionStatusText = $"Error: {ex.Message}";
        }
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

    public void Dispose()
    {
        _controller.LogAdded -= OnControllerLogAdded;
        _controller.ConnectionChanged -= OnControllerConnectionChanged;
        _controller.StoppedChanged -= OnControllerStoppedChanged;
        _controller.Dispose();
    }
}
