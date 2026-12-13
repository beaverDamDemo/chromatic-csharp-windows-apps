using System.Windows;
using Chromatic.Updates;

namespace ChromaticTables;

public partial class MainWindow
{
    private async void CheckForUpdates(object? sender, RoutedEventArgs e)
    {
        string? version = await AppUpdater.DownloadUpdateAsync();
        if (version is null) return;
        UpdateLabel.Text = $"Update {version} ready";
        UpdateLabel.ToolTip = $"Version {version} has been downloaded and installs when you close the app.";
        UpdateLabel.Visibility = Visibility.Visible;
    }
}
