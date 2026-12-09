using RoboControl.App.Services;
using RoboControl.App.ViewModels;
using RoboControl.Core.Services;

namespace RoboControl.Tests;

internal sealed class FakeTimeProvider : ITimeProvider
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken = default)
    {
        UtcNow += delay;
        return Task.CompletedTask;
    }
}

public class ControlsViewModelTests
{
    [Fact]
    public async Task Jog_Pose_Home_EStop_AndClear_WorkAndRespectLimits()
    {
        var clock = new FakeTimeProvider();
        string settingsPath = Path.Combine(Path.GetTempPath(), $"rc_ctrl_{Guid.NewGuid():N}.json");
        using var controller = new ArmController(timeProvider: clock);
        using var vm = new MainViewModel(
            controller,
            ImmediateUiDispatcher.Instance,
            clock,
            settingsService: new SettingsService(settingsPath),
            enableChartTimer: false);

        Assert.False(vm.CanMove);
        await vm.ToggleConnectionCommand.ExecuteAsync(null);
        Assert.True(vm.CanMove);

        // Jog joint 0 by +5 deg
        await vm.JogPlusCommand.ExecuteAsync(vm.Joints[0]);
        Assert.Contains(vm.CommandLog, e => e.Direction == "TX" && e.Text == "MOVE,0,95");

        // Second jog within 50 ms is throttled (preventing hold flood)
        await vm.JogPlusCommand.ExecuteAsync(vm.Joints[0]);
        Assert.Single(vm.CommandLog, e => e.Direction == "TX" && e.Text.StartsWith("MOVE,0,"));

        // Advance >= 50 ms -> next jog goes through
        clock.UtcNow += TimeSpan.FromMilliseconds(60);
        await vm.JogPlusCommand.ExecuteAsync(vm.Joints[0]);
        Assert.Contains(vm.CommandLog, e => e.Direction == "TX" && e.Text == "MOVE,0,100");

        // Out-of-bounds pose angle shows warning and clamps Shoulder (15..165)
        vm.Joints[1].TargetAngleText = "5";
        await vm.SendPoseCommand.ExecuteAsync(null);
        Assert.Contains("clamped", vm.ControlValidationMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(vm.CommandLog, e => e.Direction == "TX" && e.Text == "MOVEALL,100,15,90,30");

        // Home
        await vm.HomeCommand.ExecuteAsync(null);
        Assert.Contains(vm.CommandLog, e => e.Direction == "TX" && e.Text == "HOME");

        // Emergency stop disables movement and shows IsStopped until cleared
        await vm.EmergencyStopCommand.ExecuteAsync(null);
        Assert.True(vm.IsStopped);
        Assert.False(vm.CanMove);
        Assert.Contains(vm.CommandLog, e => e.Direction == "TX" && e.Text == "STOP");

        await vm.ClearStopCommand.ExecuteAsync(null);
        Assert.False(vm.IsStopped);
        Assert.True(vm.CanMove);
        Assert.Contains(vm.CommandLog, e => e.Direction == "TX" && e.Text == "CLEAR");
    }
}
