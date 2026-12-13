using System.Windows;
using System.Windows.Controls;
using Chromatic.Updates;

namespace ChromaticTables;

public partial class MainWindow
{
    private UpdateController? updates;
    private UpdateController Updates => updates ??= new UpdateController(this, UpdateLabel, ApplyDialogTheme);

    private async void RunStartupTasks(object? sender, RoutedEventArgs e)
    {
        ShortcutSetup.OfferChoice(this, "Chromatic Tables", ApplyDialogTheme);
        await Updates.CheckInBackgroundAsync();
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e) => await Updates.CheckNowAsync((Button)sender);
}
