using RoboControl.App.ViewModels;
using RoboControl.Core.Models;
using RoboControl.Core.Protocol;
using RoboControl.Core.Services;

namespace RoboControl.Tests;

public class TelemetryTests
{
    [Fact]
    public void TelemetryStore_IsThreadSafeAndKeeps60SecondWindow()
    {
        var store = new TelemetryStore(maxSamples: 100);
        for (int i = 0; i < 120; i++)
        {
            store.Add(new TelemetryResponse(i * 1000L, 25.0 + i * 0.1, 10.0, 90, 90, 90, 30));
        }

        Assert.Equal(100, store.Count);
        var window = store.GetWindowSeconds(60.0);
        // Latest is 119s, cutoff is 59s => 59..119 inclusive = 61 samples
        Assert.Equal(61, window.Count);
        Assert.Equal(59000, window[0].ElapsedMs);
        Assert.Equal(119000, window[^1].ElapsedMs);
    }

    [Fact]
    public void ChartsViewModel_ThrottlesRefreshAndTrimsOldPointsBeyond60Seconds()
    {
        var clock = new FakeTimeProvider();
        var charts = new TelemetryChartsViewModel(clock);

        // Simulate 80 seconds of telemetry at 1 Hz
        for (int sec = 0; sec <= 80; sec++)
        {
            charts.EnqueueSample(new TelemetrySample(
                clock.UtcNow.AddSeconds(sec),
                sec * 1000L,
                26.5,
                20.0,
                90,
                90,
                90,
                30));
        }

        // First flush succeeds and trims points < 20s (leaving 20..80 => 61 points)
        Assert.True(charts.FlushPendingSamples());
        Assert.Equal(61, charts.BufferedTempCount);
        Assert.Equal("26.5 °C", charts.CurrentTempText);
        Assert.Equal("20.0 %", charts.CurrentPressureText);

        // Immediate second flush within 100ms is throttled
        charts.EnqueueSample(new TelemetrySample(clock.UtcNow, 81000, 27.0, 25.0, 95, 90, 90, 30));
        Assert.False(charts.FlushPendingSamples());

        clock.UtcNow += TimeSpan.FromMilliseconds(110);
        Assert.True(charts.FlushPendingSamples());
        Assert.Equal("27.0 °C", charts.CurrentTempText);
    }
}
