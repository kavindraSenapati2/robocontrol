using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using RoboControl.Core.Models;

namespace RoboControl.App.ViewModels;

public sealed partial class JointControlViewModel : ObservableObject
{
    [ObservableProperty]
    private double _currentAngle;

    [ObservableProperty]
    private string _targetAngleText;

    [ObservableProperty]
    private JointConfig _config;

    public int Id => Config.Id;

    public string Name => Config.Name;

    public string LimitsHint => $"[{Config.MinAngle:0.#}° .. {Config.MaxAngle:0.#}°]";

    public JointControlViewModel(JointConfig config)
    {
        _config = config;
        _currentAngle = config.HomeAngle;
        _targetAngleText = config.HomeAngle.ToString("0.#", CultureInfo.InvariantCulture);
    }

    public void UpdateConfig(JointConfig updated)
    {
        Config = updated;
        OnPropertyChanged(nameof(LimitsHint));
    }

    public void SetTargetAngle(double angle)
    {
        double clamped = Config.Clamp(angle);
        TargetAngleText = Math.Round(clamped, 2).ToString("0.##", CultureInfo.InvariantCulture);
    }

    public bool TryParseTargetAngle(out double angle)
    {
        bool ok = double.TryParse(
            TargetAngleText?.Trim(),
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out angle);
        return ok && double.IsFinite(angle);
    }
}
