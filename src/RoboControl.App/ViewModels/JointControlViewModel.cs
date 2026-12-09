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
    private string _minAngleText;

    [ObservableProperty]
    private string _maxAngleText;

    [ObservableProperty]
    private string _homeAngleText;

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
        _minAngleText = config.MinAngle.ToString("0.#", CultureInfo.InvariantCulture);
        _maxAngleText = config.MaxAngle.ToString("0.#", CultureInfo.InvariantCulture);
        _homeAngleText = config.HomeAngle.ToString("0.#", CultureInfo.InvariantCulture);
    }

    public void UpdateConfig(JointConfig updated)
    {
        Config = updated;
        MinAngleText = updated.MinAngle.ToString("0.#", CultureInfo.InvariantCulture);
        MaxAngleText = updated.MaxAngle.ToString("0.#", CultureInfo.InvariantCulture);
        HomeAngleText = updated.HomeAngle.ToString("0.#", CultureInfo.InvariantCulture);
        OnPropertyChanged(nameof(LimitsHint));
    }

    public bool TryApplyEditedLimits(out string error)
    {
        if (!double.TryParse(MinAngleText?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double min) ||
            !double.TryParse(MaxAngleText?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double max) ||
            !double.TryParse(HomeAngleText?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double home))
        {
            error = $"{Name} limits must be valid numbers.";
            return false;
        }
        if (min < 0 || max > 180 || min > max || home < min || home > max)
        {
            error = $"{Name} limits must satisfy 0 <= Min <= Home <= Max <= 180.";
            return false;
        }

        UpdateConfig(Config with { MinAngle = min, MaxAngle = max, HomeAngle = home });
        error = string.Empty;
        return true;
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
