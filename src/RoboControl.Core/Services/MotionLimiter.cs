using RoboControl.Core.Models;

namespace RoboControl.Core.Services;

/// <summary>
/// Prevents held jog buttons from flooding the serial link (defaults to max 20 commands/sec).
/// </summary>
public sealed class JogRateLimiter
{
    private readonly ITimeProvider _time;
    private readonly TimeSpan _minInterval;
    private DateTimeOffset _lastAcceptedUtc = DateTimeOffset.MinValue;

    public JogRateLimiter(ITimeProvider? timeProvider = null, int minIntervalMs = 50)
    {
        if (minIntervalMs <= 0)
            throw new ArgumentOutOfRangeException(nameof(minIntervalMs));
        _time = timeProvider ?? SystemTimeProvider.Instance;
        _minInterval = TimeSpan.FromMilliseconds(minIntervalMs);
    }

    public bool TryAcquire()
    {
        DateTimeOffset now = _time.UtcNow;
        if (_lastAcceptedUtc != DateTimeOffset.MinValue && (now - _lastAcceptedUtc) < _minInterval)
            return false;
        _lastAcceptedUtc = now;
        return true;
    }
}

public static class PoseValidator
{
    public static (double[] ClampedAngles, IReadOnlyList<string> Warnings) ValidateAndClamp(
        IReadOnlyList<JointConfig> joints,
        double[] requested)
    {
        if (joints.Count != 4 || requested.Length != 4)
            throw new ArgumentException("Exactly 4 joints are required.");

        var clamped = new double[4];
        var warnings = new List<string>();

        for (int i = 0; i < 4; i++)
        {
            JointConfig cfg = joints[i];
            double val = requested[i];
            if (!double.IsFinite(val))
            {
                clamped[i] = cfg.HomeAngle;
                warnings.Add($"{cfg.Name} angle was invalid; reset to {cfg.HomeAngle:0.#}°.");
            }
            else if (!cfg.IsWithinLimits(val))
            {
                clamped[i] = cfg.Clamp(val);
                warnings.Add(
                    $"{cfg.Name} angle {val:0.#}° is outside [{cfg.MinAngle:0.#}°, {cfg.MaxAngle:0.#}°]; clamped to {clamped[i]:0.#}°.");
            }
            else
            {
                clamped[i] = Math.Round(val, 2);
            }
        }

        return (clamped, warnings);
    }
}
