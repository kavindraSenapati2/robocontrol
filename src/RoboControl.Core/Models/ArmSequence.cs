namespace RoboControl.Core.Models;

/// <summary>
/// Single step in a recorded arm sequence: 4 joint angles plus post-command wait in ms.
/// </summary>
public sealed record SequenceStep(
    double Joint0Deg,
    double Joint1Deg,
    double Joint2Deg,
    double Joint3Deg,
    int DelayMs = 500)
{
    public string Summary =>
        $"[{Joint0Deg:0.#}°, {Joint1Deg:0.#}°, {Joint2Deg:0.#}°, {Joint3Deg:0.#}°] wait {DelayMs} ms";
}

public sealed class ArmSequence
{
    public int SchemaVersion { get; set; } = 1;

    public string Name { get; set; } = "Default Sequence";

    public List<SequenceStep> Steps { get; set; } = new();
}
