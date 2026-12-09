using RoboControl.Core.Models;
using RoboControl.Core.Services;

namespace RoboControl.Tests;

public class SequenceTests
{
    [Fact]
    public async Task Play_CompletesAllStepsAndUpdatesSimulator()
    {
        var clock = new FakeTimeProvider();
        using var controller = new ArmController(timeProvider: clock);
        await controller.ConnectAsync("DEMO-ARM", 115200, demoMode: true, streamIntervalMs: 0);

        using var player = new SequencePlayer(controller, clock);
        var steps = new[]
        {
            new SequenceStep(120, 60, 45, 20, 300),
            new SequenceStep(90, 90, 90, 30, 200),
        };

        player.Start(steps, JointConfig.CreateDefaults(), loop: false);
        await player.WaitForCompletionAsync();

        Assert.Equal(SequencePlaybackState.Completed, player.State);
        Assert.Equal(1, player.CompletedLoops);
        Assert.Equal(500, (int)(clock.UtcNow - new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero)).TotalMilliseconds);
    }

    [Fact]
    public async Task PauseAndResume_HaltsUntilResumed_AndStopEndsLoop()
    {
        // Use a controlled time provider so step 1 waits on a signal while Pause/Stop are tested cleanly
        var stepGate = new TaskCompletionSource();
        var clock = new GatedTimeProvider(stepGate.Task);

        using var controller = new ArmController(timeProvider: clock);
        await controller.ConnectAsync("DEMO-ARM", 115200, demoMode: true, streamIntervalMs: 0);

        using var player = new SequencePlayer(controller, clock);
        var steps = new[]
        {
            new SequenceStep(110, 90, 90, 30, 200),
            new SequenceStep(80, 90, 90, 30, 200),
        };

        player.Start(steps, JointConfig.CreateDefaults(), loop: true);
        await Task.Delay(30); // Let step 0 send MOVEALL and block on stepGate
        player.Pause();
        Assert.Equal(SequencePlaybackState.Paused, player.State);

        stepGate.SetResult(); // Release step 0 delay -> step 1 should wait at Pause!
        await Task.Delay(30);
        Assert.Equal(SequencePlaybackState.Paused, player.State);

        player.Resume();
        Assert.Equal(SequencePlaybackState.Playing, player.State);
        await Task.Delay(30);

        player.Stop();
        await player.WaitForCompletionAsync();
        Assert.Equal(SequencePlaybackState.Stopped, player.State);
    }

    [Fact]
    public async Task EmergencyStop_AndDisconnect_AbortPlaybackImmediately()
    {
        var clock = new GatedTimeProvider(new TaskCompletionSource().Task);
        using var controller = new ArmController(timeProvider: clock);
        await controller.ConnectAsync("DEMO-ARM", 115200, demoMode: true, streamIntervalMs: 0);

        using var player = new SequencePlayer(controller, clock);
        var steps = new[] { new SequenceStep(130, 90, 90, 30, 5000) };

        player.Start(steps, JointConfig.CreateDefaults(), loop: false);
        await Task.Delay(30);

        await controller.EmergencyStopAsync();
        await player.WaitForCompletionAsync();
        Assert.Equal(SequencePlaybackState.Aborted, player.State);

        // Clear, restart, then simulate unexpected disconnect
        await controller.ClearStopAsync();
        player.Start(steps, JointConfig.CreateDefaults(), loop: false);
        await Task.Delay(30);

        await controller.Simulator.SimulateUnexpectedDisconnectAsync();
        await player.WaitForCompletionAsync();
        Assert.Equal(SequencePlaybackState.Aborted, player.State);
        Assert.False(controller.IsConnected);
    }

    [Fact]
    public async Task SequenceStore_SaveAndLoadRoundTrip()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"seq_{Guid.NewGuid():N}.json");
        try
        {
            var seq = new ArmSequence
            {
                Name = "Pick and Place",
                Steps =
                [
                    new SequenceStep(45, 80, 110, 75, 400),
                    new SequenceStep(135, 60, 90, 20, 650),
                ],
            };

            await SequenceStore.SaveAsync(tempFile, seq);
            var loaded = await SequenceStore.LoadAsync(tempFile);

            Assert.Equal("Pick and Place", loaded.Name);
            Assert.Equal(2, loaded.Steps.Count);
            Assert.Equal(seq.Steps[0], loaded.Steps[0]);
            Assert.Equal(seq.Steps[1], loaded.Steps[1]);
        }
        finally
        {
            if (File.Exists(tempFile))
                File.Delete(tempFile);
        }
    }

    private sealed class GatedTimeProvider(Task gate) : ITimeProvider
    {
        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;

        public async Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken = default)
        {
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
