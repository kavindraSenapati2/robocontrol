using Microsoft.Win32;

namespace RoboControl.App.Services;

public interface IFileDialogService
{
    string? PickOpenFile(string title, string filter);

    string? PickSaveFile(string title, string filter, string defaultFileName);

    void ShowWarning(string title, string message);
}

public sealed class WpfFileDialogService : IFileDialogService
{
    public string? PickOpenFile(string title, string filter)
    {
        var dlg = new OpenFileDialog { Title = title, Filter = filter };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    public string? PickSaveFile(string title, string filter, string defaultFileName)
    {
        var dlg = new SaveFileDialog
        {
            Title = title,
            Filter = filter,
            FileName = defaultFileName,
        };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    public void ShowWarning(string title, string message) =>
        System.Windows.MessageBox.Show(
            message,
            title,
            System.Windows.MessageBoxButton.OK,
            System.Windows.MessageBoxImage.Warning);
}
