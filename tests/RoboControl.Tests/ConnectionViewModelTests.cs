using RoboControl.App.Services;
using RoboControl.App.ViewModels;
using RoboControl.Core.Services;

namespace RoboControl.Tests;

public class ConnectionViewModelTests
{
    [Fact]
    public async Task DemoMode_Connect_SendsPingAndLogsPingAndOk()
    {
        string settingsPath = Path.Combine(Path.GetTempPath(), $"rc_conn_{Guid.NewGuid():N}.json");
        using var controller = new ArmController();
        using var vm = new MainViewModel(
            controller,
            ImmediateUiDispatcher.Instance,
            settingsService: new SettingsService(settingsPath),
            enableChartTimer: false);

        Assert.True(vm.IsDemoMode);
        Assert.False(vm.IsConnected);
        Assert.Contains("DEMO-ARM", vm.AvailablePorts);

        await vm.ToggleConnectionCommand.ExecuteAsync(null);

        Assert.True(vm.IsConnected);
        Assert.Equal("Disconnect", vm.ConnectButtonText);
        Assert.Contains(vm.CommandLog, e => e.Direction == "TX" && e.Text == "PING");
        Assert.Contains(vm.CommandLog, e => e.Direction == "RX" && e.Text == "OK");

        await vm.ToggleConnectionCommand.ExecuteAsync(null);
        Assert.False(vm.IsConnected);
        Assert.Equal("Connect", vm.ConnectButtonText);

        vm.ClearLogCommand.Execute(null);
        Assert.Empty(vm.CommandLog);
    }
}
