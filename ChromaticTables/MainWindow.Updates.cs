using System.Windows;
using Chromatic.Updates;

namespace ChromaticTables;

public partial class MainWindow
{
    private async void RunStartupTasks(object? sender, RoutedEventArgs e)
    {
        ShortcutSetup.OfferChoice(this, "Chromatic Tables", ApplyDialogTheme);

        string? version = await AppUpdater.DownloadUpdateAsync();
        if (version is null) return;
        UpdateLabel.Text = $"Update {version} ready";
        UpdateLabel.ToolTip = $"Version {version} has been downloaded and installs when you close the app.";
        UpdateLabel.Visibility = Visibility.Visible;
    }
}
