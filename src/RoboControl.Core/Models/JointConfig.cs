namespace RoboControl.Core.Models;

/// <summary>
/// Configuration and soft angle bounds for one robotic arm joint.
/// </summary>
public sealed record JointConfig(
    int Id,
    string Name,
    double MinAngle,
    double MaxAngle,
    double HomeAngle)
{
    public bool IsWithinLimits(double angle) => angle >= MinAngle && angle <= MaxAngle;

    public double Clamp(double angle) => Math.Clamp(angle, MinAngle, MaxAngle);

    public static IReadOnlyList<JointConfig> CreateDefaults() =>
    [
        new(0, "Base", 0, 180, 90),
        new(1, "Shoulder", 15, 165, 90),
        new(2, "Elbow", 0, 180, 90),
        new(3, "Gripper", 10, 90, 30),
    ];
}
