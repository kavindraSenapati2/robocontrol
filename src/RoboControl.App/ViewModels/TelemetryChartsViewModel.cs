using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using RoboControl.Core.Models;
using RoboControl.Core.Services;
using SkiaSharp;

namespace RoboControl.App.ViewModels;

public sealed partial class TelemetryChartsViewModel : ObservableObject
{
    public const double WindowSeconds = 60.0;
    private const int MinUiRefreshIntervalMs = 100; // <= 10 Hz chart refresh

    private readonly ConcurrentQueue<TelemetrySample> _pending = new();
    private readonly ITimeProvider _time;
    private DateTimeOffset _lastRefreshUtc = DateTimeOffset.MinValue;

    private readonly ObservableCollection<ObservablePoint> _tempPoints = new();
    private readonly ObservableCollection<ObservablePoint> _pressurePoints = new();
    private readonly ObservableCollection<ObservablePoint>[] _jointPoints =
    [
        new(), new(), new(), new()
    ];

    private readonly Axis _tempXAxis = CreateTimeAxis();
    private readonly Axis _pressureXAxis = CreateTimeAxis();
    private readonly Axis _jointsXAxis = CreateTimeAxis();

    [ObservableProperty]
    private string _currentTempText = "-- °C";

    [ObservableProperty]
    private string _currentPressureText = "-- %";

    [ObservableProperty]
    private string _jointReadoutsText = "J0: --°   J1: --°   J2: --°   J3: --°";

    public ISeries[] TemperatureSeries { get; }
    public ISeries[] PressureSeries { get; }
    public ISeries[] JointPositionsSeries { get; }

    public Axis[] TempXAxes => [_tempXAxis];
    public Axis[] PressureXAxes => [_pressureXAxis];
    public Axis[] JointsXAxes => [_jointsXAxis];

    public Axis[] TempYAxes { get; } = [CreateValueAxis("°C", 15, 55)];
    public Axis[] PressureYAxes { get; } = [CreateValueAxis("%", 0, 100)];
    public Axis[] JointsYAxes { get; } = [CreateValueAxis("deg", 0, 185)];

    public int BufferedTempCount => _tempPoints.Count;

    public TelemetryChartsViewModel(ITimeProvider? timeProvider = null)
    {
        _time = timeProvider ?? SystemTimeProvider.Instance;

        TemperatureSeries =
        [
            BuildLineSeries("Temperature", _tempPoints, SKColors.OrangeRed),
        ];
        PressureSeries =
        [
            BuildLineSeries("Pressure", _pressurePoints, SKColors.DeepSkyBlue),
        ];
        JointPositionsSeries =
        [
            BuildLineSeries("Base (J0)", _jointPoints[0], SKColors.MediumSpringGreen),
            BuildLineSeries("Shoulder (J1)", _jointPoints[1], SKColors.Gold),
            BuildLineSeries("Elbow (J2)", _jointPoints[2], SKColors.Violet),
            BuildLineSeries("Gripper (J3)", _jointPoints[3], SKColors.LightCoral),
        ];
    }

    public void EnqueueSample(TelemetrySample sample) => _pending.Enqueue(sample);

    /// <summary>
    /// Flushes queued samples into bounded 60-second series collections if >= 100ms has elapsed
    /// since the previous flush (unless force=true). Must be called on UI thread.
    /// </summary>
    public bool FlushPendingSamples(bool force = false)
    {
        if (_pending.IsEmpty)
            return false;

        DateTimeOffset now = _time.UtcNow;
        if (!force && _lastRefreshUtc != DateTimeOffset.MinValue &&
            (now - _lastRefreshUtc).TotalMilliseconds < MinUiRefreshIntervalMs)
        {
            return false;
        }

        TelemetrySample? latest = null;
        while (_pending.TryDequeue(out var sample))
        {
            double tSec = sample.ElapsedMs / 1000.0;
            _tempPoints.Add(new ObservablePoint(tSec, sample.TemperatureC));
            _pressurePoints.Add(new ObservablePoint(tSec, sample.PressurePercent));
            _jointPoints[0].Add(new ObservablePoint(tSec, sample.Joint0Deg));
            _jointPoints[1].Add(new ObservablePoint(tSec, sample.Joint1Deg));
            _jointPoints[2].Add(new ObservablePoint(tSec, sample.Joint2Deg));
            _jointPoints[3].Add(new ObservablePoint(tSec, sample.Joint3Deg));
            latest = sample;
        }

        if (latest is null)
            return false;

        _lastRefreshUtc = now;
        double maxSec = latest.ElapsedMs / 1000.0;
        double minSec = Math.Max(0.0, maxSec - WindowSeconds);
        double cutoff = maxSec - WindowSeconds;

        TrimOldPoints(_tempPoints, cutoff);
        TrimOldPoints(_pressurePoints, cutoff);
        foreach (var seriesPoints in _jointPoints)
            TrimOldPoints(seriesPoints, cutoff);

        UpdateAxisWindow(_tempXAxis, minSec, Math.Max(WindowSeconds, maxSec));
        UpdateAxisWindow(_pressureXAxis, minSec, Math.Max(WindowSeconds, maxSec));
        UpdateAxisWindow(_jointsXAxis, minSec, Math.Max(WindowSeconds, maxSec));

        CurrentTempText = $"{latest.TemperatureC:0.0} °C";
        CurrentPressureText = $"{latest.PressurePercent:0.0} %";
        JointReadoutsText =
            $"Base: {latest.Joint0Deg:0.0}°   Shoulder: {latest.Joint1Deg:0.0}°   " +
            $"Elbow: {latest.Joint2Deg:0.0}°   Gripper: {latest.Joint3Deg:0.0}°";
        return true;
    }

    public void Clear()
    {
        while (_pending.TryDequeue(out _)) { }
        _tempPoints.Clear();
        _pressurePoints.Clear();
        foreach (var seriesPoints in _jointPoints)
            seriesPoints.Clear();
        CurrentTempText = "-- °C";
        CurrentPressureText = "-- %";
        JointReadoutsText = "J0: --°   J1: --°   J2: --°   J3: --°";
    }

    private static void TrimOldPoints(ObservableCollection<ObservablePoint> points, double cutoffSec)
    {
        while (points.Count > 0 && points[0].X is double x && x < cutoffSec)
            points.RemoveAt(0);
    }

    private static void UpdateAxisWindow(Axis axis, double minSec, double maxSec)
    {
        axis.MinLimit = minSec;
        axis.MaxLimit = maxSec;
    }

    private static LineSeries<ObservablePoint> BuildLineSeries(
        string name,
        ObservableCollection<ObservablePoint> values,
        SKColor color)
    {
        return new LineSeries<ObservablePoint>
        {
            Name = name,
            Values = values,
            GeometrySize = 0,
            Fill = null,
            LineSmoothness = 0.2,
            Stroke = new SolidColorPaint(color, 2),
        };
    }

    private static Axis CreateTimeAxis() => new()
    {
        Name = "Time (s)",
        MinLimit = 0,
        MaxLimit = WindowSeconds,
        LabelsPaint = new SolidColorPaint(SKColors.LightSlateGray),
        NamePaint = new SolidColorPaint(SKColors.LightGray),
        TextSize = 11,
        NameTextSize = 11,
    };

    private static Axis CreateValueAxis(string name, double min, double max) => new()
    {
        Name = name,
        MinLimit = min,
        MaxLimit = max,
        LabelsPaint = new SolidColorPaint(SKColors.LightSlateGray),
        NamePaint = new SolidColorPaint(SKColors.LightGray),
        TextSize = 11,
        NameTextSize = 11,
    };
}
