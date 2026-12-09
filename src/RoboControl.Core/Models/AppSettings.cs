namespace RoboControl.Core.Models;

public sealed class AppSettings
{
    public int SchemaVersion { get; set; } = 1;

    public string? LastPort { get; set; } = "DEMO-ARM";

    public int BaudRate { get; set; } = 115200;

    public bool DemoMode { get; set; } = true;

    public double StepSize { get; set; } = 5.0;

    public double WindowWidth { get; set; } = 1360;

    public double WindowHeight { get; set; } = 860;

    public List<JointConfig> JointLimits { get; set; } = JointConfig.CreateDefaults().ToList();

    public static AppSettings CreateDefaults() => new();
}
