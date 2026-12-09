using RoboControl.App.Services;
using RoboControl.App.ViewModels;
using RoboControl.Core.Models;
using RoboControl.Core.Protocol;
using RoboControl.Core.Services;
using RoboControl.Core.Transport;

namespace RoboControl.Tests;

public class ReliabilityTests
{
    [Fact]
    public async Task SimulatedUsbUnplug_ShowsDisconnectedStopsPlaybackOffersReconnectAndAllowsRecovery()
    {
        string settingsPath = Path.Combine(Path.GetTempPath(), $"rc_rel_{Guid.NewGuid():N}.json");
        using var controller = new ArmController();
        using var vm = new MainViewModel(
            controller,
            ImmediateUiDispatcher.Instance,
            settingsService: new SettingsService(settingsPath),
            enableChartTimer: false);

        await vm.ToggleConnectionCommand.ExecuteAsync(null);
        Assert.True(vm.IsConnected);
        Assert.False(vm.ShowReconnect);

        // Start a multi-step sequence and simulate USB unplug mid-run
        vm.NewStepDelayMs = 2000;
        vm.RecordSequenceStepCommand.Execute(null);
        vm.PlaySequenceCommand.Execute(null);
        await Task.Delay(30);

        await controller.Simulator.SimulateUnexpectedDisconnectAsync();

        Assert.False(vm.IsConnected);
        Assert.Contains("Disconnected", vm.ConnectionStatusText);
        Assert.True(vm.ShowReconnect);
        Assert.Contains("Aborted", vm.SequenceStatusText);

        // Reconnect works cleanly without restarting the app
        await vm.ReconnectCommand.ExecuteAsync(null);
        Assert.True(vm.IsConnected);
        Assert.False(vm.ShowReconnect);
    }

    [Fact]
    public async Task SilentDevice_LogsTimeoutAfter500MsWithoutHanging()
    {
        var clock = new FakeTimeProvider();
        var silent = new SilentMockSerialService();
        using var controller = new ArmController(realFactory: () => silent, timeProvider: clock);

        var logs = new List<CommandLogEntry>();
        controller.LogAdded += entry => logs.Add(entry);

        await controller.ConnectAsync("COM99", 115200, demoMode: false, streamIntervalMs: 0);

        Assert.Contains(logs, l => l.Direction == "WARN" && l.Text.Contains("timeout", StringComparison.OrdinalIgnoreCase));
        Assert.True(controller.IsConnected);
    }

    [Fact]
    public async Task MalformedLines_AreLoggedAndIgnoredWhileValidRepliesStillWork()
    {
        var mock = new CustomMockSerialService();
        using var controller = new ArmController(realFactory: () => mock);

        var logs = new List<CommandLogEntry>();
        controller.LogAdded += entry => logs.Add(entry);

        mock.OnSend = line =>
        {
            if (line == "PING")
            {
                mock.Emit("###CORRUPT_NOISE@@@");
                mock.Emit("TEL,bad,nan,1,2");
                mock.Emit("OK");
            }
        };

        await controller.ConnectAsync("COM5", 115200, demoMode: false, streamIntervalMs: 0);

        Assert.Equal(2, controller.MalformedLineCount);
        Assert.Contains(logs, l => l.Direction == "WARN" && l.Text.Contains("Malformed line ignored"));
        Assert.Contains(logs, l => l.Direction == "RX" && l.Text == "OK");
    }

    private sealed class SilentMockSerialService : ISerialService
    {
        public bool IsConnected { get; private set; }
        public string? PortName => IsConnected ? "COM99" : null;
        public event Action<string>? LineReceived;
        public event Action<string>? Disconnected;

        public IReadOnlyList<string> GetAvailablePorts() => ["COM99"];
        public Task ConnectAsync(string portName, int baudRate, CancellationToken cancellationToken = default)
        {
            IsConnected = true;
            LineReceived?.Invoke("READY");
            return Task.CompletedTask;
        }
        public Task DisconnectAsync() { IsConnected = false; return Task.CompletedTask; }
        public Task SendLineAsync(string line, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Dispose() { IsConnected = false; Disconnected?.Invoke("Disposed"); }
    }

    private sealed class CustomMockSerialService : ISerialService
    {
        public bool IsConnected { get; private set; }
        public string? PortName => IsConnected ? "COM5" : null;
        public Action<string>? OnSend { get; set; }
        public event Action<string>? LineReceived;
        public event Action<string>? Disconnected;

        public void Emit(string line) => LineReceived?.Invoke(line);
        public IReadOnlyList<string> GetAvailablePorts() => ["COM5"];
        public Task ConnectAsync(string portName, int baudRate, CancellationToken cancellationToken = default)
        {
            IsConnected = true;
            return Task.CompletedTask;
        }
        public Task DisconnectAsync() { IsConnected = false; return Task.CompletedTask; }
        public Task SendLineAsync(string line, CancellationToken cancellationToken = default)
        {
            OnSend?.Invoke(line);
            return Task.CompletedTask;
        }
        public void Dispose() { IsConnected = false; _ = Disconnected; }
    }
}
