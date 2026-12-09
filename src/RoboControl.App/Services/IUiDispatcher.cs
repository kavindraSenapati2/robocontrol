using System.Windows;

namespace RoboControl.App.Services;

/// <summary>
/// Marshals callbacks from background serial/simulator threads onto the UI thread,
/// allowing ViewModels to remain unit-testable without a running WPF Application.
/// </summary>
public interface IUiDispatcher
{
    void Invoke(Action action);
}

public sealed class WpfUiDispatcher : IUiDispatcher
{
    public void Invoke(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
            action();
        else
            dispatcher.BeginInvoke(action);
    }
}

public sealed class ImmediateUiDispatcher : IUiDispatcher
{
    public static ImmediateUiDispatcher Instance { get; } = new();

    public void Invoke(Action action) => action();
}
