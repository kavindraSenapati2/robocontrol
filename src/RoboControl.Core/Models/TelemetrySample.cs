namespace RoboControl.Core.Models;

/// <summary>
/// One timestamped telemetry snapshot recorded from the robotic arm.
/// </summary>
public sealed record TelemetrySample(
    DateTimeOffset TimestampUtc,
    long ElapsedMs,
    double TemperatureC,
    double PressurePercent,
    double Joint0Deg,
    double Joint1Deg,
    double Joint2Deg,
    double Joint3Deg);
