using System.ComponentModel;
using System.Windows;
using RoboControl.App.ViewModels;

namespace RoboControl.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (DataContext is IDisposable disposable)
            disposable.Dispose();
        base.OnClosing(e);
    }
}
