using RoboControl.Core.Models;
using RoboControl.Core.Protocol;

namespace RoboControl.Core.Services;

/// <summary>
/// Thread-safe bounded ring-buffer of telemetry samples for rolling chart windows and CSV export.
/// </summary>
public sealed class TelemetryStore
{
    private readonly object _lock = new();
    private readonly List<TelemetrySample> _samples = new();
    private readonly int _maxSamples;
    private readonly ITimeProvider _time;

    public TelemetryStore(int maxSamples = 5000, ITimeProvider? timeProvider = null)
    {
        if (maxSamples <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxSamples));
        _maxSamples = maxSamples;
        _time = timeProvider ?? SystemTimeProvider.Instance;
    }

    public int Count
    {
        get { lock (_lock) return _samples.Count; }
    }

    public TelemetrySample Add(TelemetryResponse response)
    {
        var sample = new TelemetrySample(
            _time.UtcNow,
            response.ElapsedMs,
            response.TemperatureC,
            response.PressurePercent,
            response.Joint0Deg,
            response.Joint1Deg,
            response.Joint2Deg,
            response.Joint3Deg);

        lock (_lock)
        {
            _samples.Add(sample);
            if (_samples.Count > _maxSamples)
                _samples.RemoveRange(0, _samples.Count - _maxSamples);
        }

        return sample;
    }

    public IReadOnlyList<TelemetrySample> GetSnapshot()
    {
        lock (_lock)
            return _samples.ToArray();
    }

    public IReadOnlyList<TelemetrySample> GetWindowSeconds(double windowSeconds = 60.0)
    {
        lock (_lock)
        {
            if (_samples.Count == 0)
                return [];

            long latestMs = _samples[^1].ElapsedMs;
            long cutoffMs = latestMs - (long)(windowSeconds * 1000.0);
            int firstIdx = 0;
            while (firstIdx < _samples.Count && _samples[firstIdx].ElapsedMs < cutoffMs)
                firstIdx++;

            return _samples.Skip(firstIdx).ToArray();
        }
    }

    public void Clear()
    {
        lock (_lock)
            _samples.Clear();
    }
}
